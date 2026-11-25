using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Converters;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Recommendations;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Messages;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.Services;

namespace YtMusicPlayer.ViewModels;

/// <summary>ViewModel for the home page: personal mixes, "because you listened", artist radios, genre charts.</summary>
public sealed partial class HomeViewModel : ObservableObject, IRecipient<LanguageChangedMessage>, IRecipient<LibrarySyncedMessage>
{
    // The feed is rebuilt at most this often when the page re-appears (manual refresh always works).
    private static readonly TimeSpan s_autoRefreshInterval = TimeSpan.FromHours(3);

    // Older sessions of other devices are not offered any more.
    private static readonly TimeSpan s_continueMaxAge = TimeSpan.FromDays(7);

    private const int ChartLength = 50;
    private const int QuickPickCount = 15;

    private readonly RecommendationEngine _engine;
    private readonly IChartService _charts;
    private readonly ILibraryRepository _library;
    private readonly PlayerViewModel _player;
    private readonly INavigationService _navigation;
    private readonly IPlaybackSessionRepository _sessions;
    private readonly IDeviceIdentity _device;
    private readonly TimeProvider _time;
    private DateTimeOffset? _builtAt;

    public HomeViewModel(
        RecommendationEngine engine,
        IChartService charts,
        ILibraryRepository library,
        PlayerViewModel player,
        INavigationService navigation,
        IPlaybackSessionRepository sessions,
        IDeviceIdentity device,
        TimeProvider time)
    {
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
    public void Receive(LibrarySyncedMessage message) => _ = LoadContinueAsync();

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
    public ObservableCollection<Track> QuickPicks { get; } = [];

    /// <summary>"New for you": never-played tracks matching the user's taste.</summary>
    public ObservableCollection<Track> NewForYou { get; } = [];

    [ObservableProperty]
    public partial bool HasQuickPicks { get; set; }

    [ObservableProperty]
    public partial bool HasNewForYou { get; set; }

    [ObservableProperty]
    public partial Track? SelectedQuickPick { get; set; }

    [ObservableProperty]
    public partial Track? SelectedNewTrack { get; set; }

    /// <summary>Daily Mixes and Discover Mix.</summary>
    public ObservableCollection<MixCard> Mixes { get; } = [];

    /// <summary>Radios from the latest played tracks.</summary>
    public ObservableCollection<MixCard> BecauseYouListened { get; } = [];

    /// <summary>Artist radio stations.</summary>
    public ObservableCollection<MixCard> ArtistRadios { get; } = [];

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

        if (_builtAt is { } builtAt && DateTimeOffset.UtcNow - builtAt < s_autoRefreshInterval)
        {
            return;
        }

        Greeting = CreateGreeting();
        await RefreshAsync();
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
            var sessions = await _sessions.GetAllAsync();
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
        StatusText = AppResources.Home_Preparing;

        try
        {
            var recent = await _library.GetRecentlyPlayedAsync(QuickPickCount);
            Replace(QuickPicks, recent);
            HasQuickPicks = QuickPicks.Count > 0;

            var feed = await _engine.BuildHomeFeedAsync();

            HasMixes = Fill(Mixes, feed, FeedSectionKind.Mixes);
            HasBecauseYouListened = Fill(BecauseYouListened, feed, FeedSectionKind.BecauseYouListened);
            Replace(NewForYou, feed.Where(f => f.Kind == FeedSectionKind.NewForYou).SelectMany(f => f.Playlists).SelectMany(p => p.Tracks).ToList());
            HasNewForYou = NewForYou.Count > 0;
            HasArtistRadios = Fill(ArtistRadios, feed, FeedSectionKind.ArtistRadios);
            _builtAt = DateTimeOffset.UtcNow;

            StatusText = feed.Count == 0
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
    partial void OnSelectedNewTrackChanged(Track? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedNewTrack = null;
        _ = _player.StartRadioAsync(value);
    }

    private static void Replace(ObservableCollection<Track> target, IReadOnlyList<Track> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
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
            Loc.Format(AppResources.Home_TrendsFormat, tile.Name),
            ThumbnailUrl: null,
            ct => _charts.GetTopTracksAsync(tile.Query, ChartLength, ct)));

    private static string CreateGreeting() => DateTime.Now.Hour switch
    {
        >= 5 and < 12 => AppResources.Home_GoodMorning,
        >= 12 and < 18 => AppResources.Home_GoodAfternoon,
        _ => AppResources.Home_GoodEvening,
    };

    private static bool Fill(ObservableCollection<MixCard> target, IReadOnlyList<FeedSection> feed, FeedSectionKind kind)
    {
        target.Clear();
        foreach (var playlist in feed.Where(s => s.Kind == kind).SelectMany(s => s.Playlists))
        {
            target.Add(MixCard.From(playlist));
        }

        return target.Count > 0;
    }
}
