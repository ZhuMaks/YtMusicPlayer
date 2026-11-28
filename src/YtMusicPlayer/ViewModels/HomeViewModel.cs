using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Collections;
using YtMusicPlayer.Converters;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Recommendations;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Messages;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.Services;

namespace YtMusicPlayer.ViewModels;

/// <summary>
/// ViewModel for the home page, in the spirit of YouTube Music: moods and genres, continue listening,
/// mixes from songs, listen again, own mixes, the user's playlists, an artist shelf, "because you
/// listened", new for you, covers and remixes, long videos, artist radios.
/// </summary>
/// <remarks>
/// The built feed is saved to a file and shown at once on the next start; it is rebuilt in the
/// background when it is older than a few hours. The personal mixes (RecommendationEngine) and the
/// search-based shelves (DiscoveryShelfBuilder) are built at the same time, each shown when ready.
/// </remarks>
public sealed partial class HomeViewModel : ObservableObject, IRecipient<LanguageChangedMessage>, IRecipient<LibrarySyncedMessage>
{
    // The feed is rebuilt at most this often when the page re-appears (manual refresh always works).
    private static readonly TimeSpan s_autoRefreshInterval = TimeSpan.FromHours(3);

    // Older sessions of other devices are not offered any more.
    private static readonly TimeSpan s_continueMaxAge = TimeSpan.FromDays(7);

    // Shelves built by RecommendationEngine; all other kinds come from DiscoveryShelfBuilder.
    private static readonly FeedSectionKind[] s_engineKinds =
        [FeedSectionKind.Mixes, FeedSectionKind.NewForYou, FeedSectionKind.BecauseYouListened, FeedSectionKind.ArtistRadios];

    private const int ChartLength = 50;
    private const int QuickPickCount = 15;

    private readonly RecommendationEngine _engine;
    private readonly ViewCounts _viewCounts;
    private readonly IChartService _charts;
    private readonly ILibraryRepository _library;
    private readonly PlayerViewModel _player;
    private readonly INavigationService _navigation;
    private readonly IPlaybackSessionRepository _sessions;
    private readonly IDeviceIdentity _device;
    private readonly TimeProvider _time;
    private readonly DiscoveryShelfBuilder _discovery;
    private readonly IPlaylistRepository _playlists;
    private readonly IPlaylistProvider _youTubePlaylists;
    private readonly IAuthService _auth;
    private readonly CommunityPlaylistFinder _community;
    private readonly PlaylistOpener _opener;
    private readonly string _cachePath = Path.Combine(FileSystem.CacheDirectory, "home-feed.json");
    private List<FeedSection> _sections = [];
    private bool _cacheLoaded;
    private DateTimeOffset? _builtAt;
    private bool _rebuiltAfterSync;

    public HomeViewModel(
        RecommendationEngine engine,
        IChartService charts,
        ILibraryRepository library,
        PlayerViewModel player,
        INavigationService navigation,
        IPlaybackSessionRepository sessions,
        IDeviceIdentity device,
        TimeProvider time,
        DiscoveryShelfBuilder discovery,
        IPlaylistRepository playlists,
        IPlaylistProvider youTubePlaylists,
        IAuthService auth,
        CommunityPlaylistFinder community,
        PlaylistOpener opener,
        ViewCounts viewCounts)
    {
        _viewCounts = viewCounts;
        _community = community;
        _opener = opener;
        _discovery = discovery;
        _playlists = playlists;
        _youTubePlaylists = youTubePlaylists;
        _auth = auth;
        SpotlightTitle = string.Empty;
        _engine = engine;
        _charts = charts;
        _library = library;
        _player = player;
        _navigation = navigation;
        _sessions = sessions;
        _device = device;
        _time = time;
        StatusText = string.Empty;
        Greeting = CreateGreeting();
        WeakReferenceMessenger.Default.Register<LanguageChangedMessage>(this);
        WeakReferenceMessenger.Default.Register<LibrarySyncedMessage>(this);
    }

    // Another device may have played something since.
    // On the first start of the day the feed is often built before the sync has brought what was
    // played on the other device; it is rebuilt once when that arrives. A feed that could not be
    // built (no network yet) is tried again too.
    public void Receive(LibrarySyncedMessage message)
    {
        _ = LoadContinueAsync();
        _ = LoadLocalShelvesAsync(includeYouTube: false);

        // While a build runs, the next sync message brings it here again.
        if (!IsLoading && (!_rebuiltAfterSync || _builtAt is null))
        {
            _rebuiltAfterSync = true;
            _ = RefreshAsync();
        }
    }

    /// <summary>What another device played more recently than this one, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasContinue), nameof(ContinueCaption), nameof(ContinueTitle), nameof(ContinueDetail), nameof(ContinueThumbnail))]
    public partial PlaybackSession? ContinueSession { get; set; }

    public bool HasContinue => ContinueSession is { Tracks.Count: > 0 };

    public string ContinueCaption => ContinueSession is { } session ? Loc.Format(AppResources.Home_ContinueFromFormat, session.DeviceName) : string.Empty;

    public string ContinueTitle => ContinueTrack?.Title ?? string.Empty;

    public string ContinueDetail => ContinueSession is { Tracks: [var track, ..] } session
        ? Loc.Format(AppResources.Home_StoppedAtFormat, track.Artist, TimeFormatter.Format(session.Position))
        : string.Empty;

    public string? ContinueThumbnail => ContinueTrack?.ThumbnailUrl;

    // The track the other device stopped on (the list pattern reads index 0 directly, no LINQ).
    private Track? ContinueTrack => ContinueSession is { Tracks: [var track, ..] } ? track : null;

    // Card subtitles, greeting and status were built in the old language: rebuild on next appearing.
    public void Receive(LanguageChangedMessage message)
    {
        Greeting = CreateGreeting();
        _builtAt = null;
    }

    /// <summary>"Listen again": recently played tracks in a compact 4-row grid.</summary>
    public BulkObservableCollection<Track> QuickPicks { get; } = [];

    /// <summary>"New for you": never-played tracks matching the user's taste.</summary>
    public BulkObservableCollection<Track> NewForYou { get; } = [];

    /// <summary>"Mixes from songs": a tap starts a radio of that song.</summary>
    public BulkObservableCollection<Track> SongsForYou { get; } = [];

    /// <summary>Tracks of the featured artist (<see cref="SpotlightTitle"/>).</summary>
    public BulkObservableCollection<Track> SpotlightTracks { get; } = [];

    public BulkObservableCollection<Track> CoversAndRemixes { get; } = [];

    public BulkObservableCollection<Track> LongVideos { get; } = [];

    /// <summary>"New artists for you": one song each from artists never played before.</summary>
    public BulkObservableCollection<Track> NewArtists { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDiscovery))]
    public partial bool HasNewArtists { get; set; }

    /// <summary>Whether "Discover something new" has anything to play.</summary>
    public bool HasDiscovery => HasNewArtists || HasNewForYou;

    /// <summary>Public playlists other people made with the user's favourite artists.</summary>
    public BulkObservableCollection<PlaylistInfo> CommunityPlaylists { get; } = [];

    [ObservableProperty]
    public partial bool HasCommunityPlaylists { get; set; }

    [ObservableProperty]
    public partial PlaylistInfo? SelectedCommunityPlaylist { get; set; }

    /// <summary>"From your library": own playlists, then YouTube ones when signed in.</summary>
    public BulkObservableCollection<PlaylistInfo> LibraryPlaylists { get; } = [];

    [ObservableProperty]
    public partial bool HasSongsForYou { get; set; }

    [ObservableProperty]
    public partial bool HasSpotlight { get; set; }

    [ObservableProperty]
    public partial string SpotlightTitle { get; set; }

    [ObservableProperty]
    public partial bool HasCoversAndRemixes { get; set; }

    [ObservableProperty]
    public partial bool HasLongVideos { get; set; }

    [ObservableProperty]
    public partial bool HasLibraryPlaylists { get; set; }

    /// <summary>A track tapped on one of the discovery shelves.</summary>
    [ObservableProperty]
    public partial Track? SelectedShelfTrack { get; set; }

    [ObservableProperty]
    public partial PlaylistInfo? SelectedLibraryPlaylist { get; set; }

    [ObservableProperty]
    public partial bool HasQuickPicks { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDiscovery))]
    public partial bool HasNewForYou { get; set; }

    [ObservableProperty]
    public partial Track? SelectedQuickPick { get; set; }

    [ObservableProperty]
    public partial Track? SelectedNewTrack { get; set; }

    /// <summary>Daily Mixes and Discover Mix.</summary>
    public BulkObservableCollection<MixCard> Mixes { get; } = [];

    /// <summary>Radios from the latest played tracks.</summary>
    public BulkObservableCollection<MixCard> BecauseYouListened { get; } = [];

    /// <summary>Artist radio stations.</summary>
    public BulkObservableCollection<MixCard> ArtistRadios { get; } = [];

    /// <summary>Genre chart tiles (static list, loaded on tap).</summary>
    public IReadOnlyList<GenreTile> Genres { get; } = GenreTile.All;

    [ObservableProperty]
    public partial bool HasMixes { get; set; }

    [ObservableProperty]
    public partial bool HasBecauseYouListened { get; set; }

    [ObservableProperty]
    public partial bool HasArtistRadios { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string StatusText { get; set; }

    public bool HasStatus => StatusText.Length > 0;

    /// <summary>Greeting that depends on the time of day, as in Spotify.</summary>
    [ObservableProperty]
    public partial string Greeting { get; set; }

    [ObservableProperty]
    public partial MixCard? SelectedCard { get; set; }


    /// <summary>Called when the page appears: builds the feed if it is missing or old.</summary>
    [RelayCommand]
    private async Task AppearingAsync()
    {
        _ = LoadContinueAsync();
        ShowItemMenuTipOnce();

        // The saved feed appears at once; it is rebuilt below only if it is old.
        if (!_cacheLoaded)
        {
            _cacheLoaded = true;
            await LoadCachedFeedAsync();
        }

        if (_builtAt is { } builtAt && DateTimeOffset.UtcNow - builtAt < s_autoRefreshInterval)
        {
            await LoadLocalShelvesAsync(includeYouTube: false);
            return;
        }

        Greeting = CreateGreeting();
        await RefreshAsync();
    }

    // Holding a card is not something people guess: say it once.
    private void ShowItemMenuTipOnce()
    {
        const string Key = "tips.item-menu";
        if (Preferences.Default.Get(Key, false))
        {
            return;
        }

        Preferences.Default.Set(Key, true);
        _player.ShowInfo(DeviceInfo.Platform == DevicePlatform.Android ? AppResources.Tip_HoldItem : AppResources.Tip_RightClickItem);
    }

    [RelayCommand]
    private Task ContinueListeningAsync()
    {
        if (ContinueSession is not { } session)
        {
            return Task.CompletedTask;
        }

        // Playing here makes this device's session the newest one, so the card would hide anyway.
        ContinueSession = null;
        return _player.ResumeAsync(session);
    }

    // Newest session of another device, if it is newer than this device's own and not too old.
    private async Task LoadContinueAsync()
    {
        try
        {
            var sessions = await Task.Run(() => _sessions.GetAllAsync());
            var own = sessions.FirstOrDefault(s => s.DeviceId == _device.Id);
            var now = _time.GetUtcNow();

            ContinueSession = sessions
                .Where(s => s.DeviceId != _device.Id && s.Tracks.Count > 0)
                .Where(s => now - s.UpdatedAt < s_continueMaxAge && (own is null || s.UpdatedAt > own.UpdatedAt))
                .MaxBy(s => s.UpdatedAt);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"[Home] Loading playback sessions failed: {ex}");
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;

        // With a saved feed on screen there is nothing to announce: it is updated in place.
        StatusText = _sections.Count == 0 ? AppResources.Home_Preparing : string.Empty;

        try
        {
            await LoadLocalShelvesAsync(includeYouTube: true);

            // All parts are built at the same time; each is shown as soon as it is ready.
            // On worker threads: SQLite queries run synchronously inside their "async" methods, so
            // started from here they would hold the UI thread (and with a big history, freeze it).
            var discovery = Task.Run(() => _discovery.BuildAsync());
            var community = Task.Run(() => _community.FindAsync());
            var engine = Task.Run(() => _engine.BuildHomeFeedAsync());
            var gotEngine = ReplaceSections(kind => s_engineKinds.Contains(kind), await engine);
            var gotDiscovery = ReplaceSections(kind => !s_engineKinds.Contains(kind), await discovery);
            var gotCommunity = ReplaceCommunity(await community);

            // Nothing came back (offline, YouTube not answering): keep what is shown and try again
            // on the next visit or sync, instead of saving an empty feed as if it were fresh.
            if (gotEngine || gotDiscovery || gotCommunity)
            {
                _builtAt = DateTimeOffset.UtcNow;
                await SaveCachedFeedAsync();
            }

            StatusText = _sections.Count == 0
                ? AppResources.Home_EmptyFeed
                : string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = Loc.Format(AppResources.Home_FeedErrorFormat, ex.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    // Local data, cheap to read on every visit: recently played and the user's playlists.
    // YouTube playlists cost API quota, so they are fetched only on a full refresh.
    private async Task LoadLocalShelvesAsync(bool includeYouTube)
    {
        try
        {
            // Worker thread: SQLite's "async" queries run synchronously and held up opening the tab.
            var (recent, own) = await Task.Run(async () => (
                await _library.GetRecentlyPlayedAsync(QuickPickCount),
                await _playlists.GetPlaylistsAsync()));
            Replace(QuickPicks, recent);
            HasQuickPicks = QuickPicks.Count > 0;

            var playlists = new List<PlaylistInfo>(own);
            var youTube = LibraryPlaylists.Where(p => p.Source == PlaylistSource.YouTube).ToList();
            if (includeYouTube && _auth.IsSignedIn)
            {
                try
                {
                    youTube = [.. await _youTubePlaylists.GetPlaylistsAsync()];
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Debug.WriteLine($"[Home] YouTube playlists failed: {ex.Message}");
                }
            }

            playlists.AddRange(youTube);
            HasLibraryPlaylists = Replace(LibraryPlaylists, playlists);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Debug.WriteLine($"[Home] Loading local shelves failed: {ex}");
        }
    }

    // An empty result usually means a network problem, not an empty taste: the old shelves stay.
    private bool ReplaceSections(Func<FeedSectionKind, bool> owns, IReadOnlyList<FeedSection> fresh)
    {
        if (fresh.Count == 0)
        {
            return false;
        }

        _sections = [.. _sections.Where(s => !owns(s.Kind)), .. fresh];
        ApplyFeed();
        return true;
    }

    private bool ReplaceCommunity(IReadOnlyList<PlaylistInfo> fresh)
    {
        if (fresh.Count == 0)
        {
            return false;
        }

        HasCommunityPlaylists = Replace(CommunityPlaylists, fresh);
        return true;
    }

    /// <summary>Raised after the shelves got new content (the page then shows the parked shelves).</summary>
    public event EventHandler? FeedApplied;

    private void ApplyFeed()
    {
        HasMixes = Fill(Mixes, _sections, FeedSectionKind.Mixes);
        HasBecauseYouListened = Fill(BecauseYouListened, _sections, FeedSectionKind.BecauseYouListened);
        HasArtistRadios = Fill(ArtistRadios, _sections, FeedSectionKind.ArtistRadios);
        HasNewForYou = Replace(NewForYou, TracksOf(FeedSectionKind.NewForYou));
        HasSongsForYou = Replace(SongsForYou, TracksOf(FeedSectionKind.SongsForYou));
        HasCoversAndRemixes = Replace(CoversAndRemixes, TracksOf(FeedSectionKind.CoversAndRemixes));
        HasLongVideos = Replace(LongVideos, TracksOf(FeedSectionKind.LongVideos));
        HasNewArtists = Replace(NewArtists, TracksOf(FeedSectionKind.NewArtists));

        var spotlight = _sections.Where(s => s.Kind == FeedSectionKind.ArtistSpotlight).SelectMany(s => s.Playlists).FirstOrDefault();
        SpotlightTitle = spotlight?.Title ?? string.Empty;
        HasSpotlight = Replace(SpotlightTracks, spotlight?.Tracks ?? Array.Empty<Track>());
        _viewCounts.Prefetch(SongsForYou.Concat(QuickPicks).Concat(NewForYou).Concat(SpotlightTracks)
            .Concat(NewArtists).Concat(CoversAndRemixes).Concat(LongVideos).Select(t => t.Id));
        FeedApplied?.Invoke(this, EventArgs.Empty);
    }

    private IEnumerable<Track> TracksOf(FeedSectionKind kind) =>
        _sections.Where(s => s.Kind == kind).SelectMany(s => s.Playlists).SelectMany(p => p.Tracks);

    private async Task LoadCachedFeedAsync()
    {
        try
        {
            if (!File.Exists(_cachePath))
            {
                return;
            }

            var json = await File.ReadAllTextAsync(_cachePath);
            if (HomeFeedSerializer.FromJson(json) is { } cached)
            {
                _sections = [.. cached.Sections];
                _builtAt = cached.BuiltAt;
                ApplyFeed();
                HasCommunityPlaylists = Replace(CommunityPlaylists, cached.CommunityPlaylists ?? Array.Empty<PlaylistInfo>());
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[Home] Reading the saved feed failed: {ex.Message}");
        }
    }

    private async Task SaveCachedFeedAsync()
    {
        try
        {
            var snapshot = new HomeFeedSnapshot(_builtAt ?? DateTimeOffset.UtcNow, _sections, CommunityPlaylists.ToList());
            await File.WriteAllTextAsync(_cachePath, HomeFeedSerializer.ToJson(snapshot));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[Home] Saving the feed failed: {ex.Message}");
        }
    }

    // Any track on a discovery shelf starts a radio of that song, as in YouTube Music.
    partial void OnSelectedShelfTrackChanged(Track? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedShelfTrack = null;
        _ = _player.StartRadioAsync(value);
    }

    partial void OnSelectedLibraryPlaylistChanged(PlaylistInfo? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedLibraryPlaylist = null;
        _ = _opener.OpenAsync(value);
    }

    partial void OnSelectedCommunityPlaylistChanged(PlaylistInfo? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedCommunityPlaylist = null;
        _ = _opener.OpenAsync(value);
    }

    /// <summary>The artist shelf's heading: all of that artist's tracks as a list.</summary>
    [RelayCommand]
    private Task OpenSpotlightAsync()
    {
        if (SpotlightTracks.Count == 0)
        {
            return Task.CompletedTask;
        }

        var tracks = SpotlightTracks.ToList();
        return _navigation.OpenPlaylistAsync(new PlaylistRequest(SpotlightTitle, tracks[0].ThumbnailUrl, _ => Task.FromResult<IReadOnlyList<Track>>(tracks)));
    }

    // As in YouTube Music: a quick pick starts a radio of that song.
    partial void OnSelectedQuickPickChanged(Track? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedQuickPick = null;
        _ = _player.StartRadioAsync(value);
    }

    // A new track starts a radio, so the user hears more in that direction.
    /// <summary>
    /// "Discover something new": the never-heard tracks and new artists of the home page in a random
    /// order, as one queue; autoplay then keeps going with similar music.
    /// </summary>
    [RelayCommand]
    private Task PlayDiscoveryAsync()
    {
        var tracks = NewArtists.Concat(NewForYou).DistinctBy(t => t.Id, StringComparer.Ordinal).ToList();
        if (tracks.Count == 0)
        {
            _player.ShowInfo(AppResources.Home_DiscoverEmpty);
            return Task.CompletedTask;
        }

        Random.Shared.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(tracks));
        return _player.PlayAsync(tracks, 0);
    }

    partial void OnSelectedNewTrackChanged(Track? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedNewTrack = null;
        _ = _player.StartRadioAsync(value);
    }

    // Returns whether the collection has items (for the shelf's visibility flag).
    private static bool Replace<T>(BulkObservableCollection<T> target, IEnumerable<T> items)
    {
        target.ReplaceAll(items);
        return target.Count > 0;
    }

    partial void OnSelectedCardChanged(MixCard? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedCard = null;
        // The card title is the localized one ("Your top"), the playlist keeps the Core name.
        _ = _navigation.OpenPlaylistAsync(PlaylistRequest.FromPlaylist(value.Playlist) with { Title = value.Title });
    }

    // The chart is fetched only now, when the user actually opens the genre.
    [RelayCommand]
    private Task OpenGenreAsync(GenreTile tile) =>
        _navigation.OpenPlaylistAsync(new PlaylistRequest(
            tile.IsMood ? tile.Name : Loc.Format(AppResources.Home_TrendsFormat, tile.Name),
            ThumbnailUrl: null,
            ct => _charts.GetTopTracksAsync(tile.Query, ChartLength, ct)));

    private static string CreateGreeting() => DateTime.Now.Hour switch
    {
        >= 5 and < 12 => AppResources.Home_GoodMorning,
        >= 12 and < 18 => AppResources.Home_GoodAfternoon,
        _ => AppResources.Home_GoodEvening,
    };

    private static bool Fill(BulkObservableCollection<MixCard> target, IReadOnlyList<FeedSection> feed, FeedSectionKind kind)
    {
        target.ReplaceAll(feed.Where(s => s.Kind == kind).SelectMany(s => s.Playlists).Select(MixCard.From));
        return target.Count > 0;
    }
}
