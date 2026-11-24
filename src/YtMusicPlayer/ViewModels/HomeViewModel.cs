using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Recommendations;
using YtMusicPlayer.Messages;
using YtMusicPlayer.Services;

namespace YtMusicPlayer.ViewModels;

/// <summary>ViewModel for the home page: personal mixes, "because you listened", artist radios, genre charts.</summary>
public sealed partial class HomeViewModel : ObservableObject, IRecipient<LibraryUpdatedMessage>
{
    // The feed is rebuilt at most this often when the page re-appears (manual refresh always works).
    private static readonly TimeSpan s_autoRefreshInterval = TimeSpan.FromHours(3);

    private const int ChartLength = 50;
    private const int QuickPickCount = 20;
    private const int PopularCount = 20;

    private readonly RecommendationEngine _engine;
    private readonly IChartService _charts;
    private readonly ILibraryRepository _library;
    private readonly PlayerViewModel _player;
    private readonly INavigationService _navigation;
    private DateTimeOffset? _builtAt;

    public HomeViewModel(
        RecommendationEngine engine,
        IChartService charts,
        ILibraryRepository library,
        PlayerViewModel player,
        INavigationService navigation)
    {
        _engine = engine;
        _charts = charts;
        _library = library;
        _player = player;
        _navigation = navigation;
        StatusText = string.Empty;
        Greeting = CreateGreeting();

        // Listen for "the library changed a lot" (history import) from anywhere in the app.
        WeakReferenceMessenger.Default.Register(this);
    }

    /// <summary>"Listen again": recently played tracks in a compact 4-row grid.</summary>
    public ObservableCollection<Track> QuickPicks { get; } = [];

    /// <summary>"Popular in Ukraine" chart.</summary>
    public ObservableCollection<Track> Popular { get; } = [];

    [ObservableProperty]
    public partial bool HasQuickPicks { get; set; }

    [ObservableProperty]
    public partial bool HasPopular { get; set; }

    [ObservableProperty]
    public partial Track? SelectedQuickPick { get; set; }

    [ObservableProperty]
    public partial Track? SelectedPopular { get; set; }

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
        if (_builtAt is { } builtAt && DateTimeOffset.UtcNow - builtAt < s_autoRefreshInterval)
        {
            return;
        }

        Greeting = CreateGreeting();
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        StatusText = "Готую ваші мікси…";

        // The chart does not depend on the feed: load it in parallel.
        var popularTask = LoadPopularAsync();
        try
        {
            var recent = await _library.GetRecentlyPlayedAsync(QuickPickCount);
            Replace(QuickPicks, recent);
            HasQuickPicks = QuickPicks.Count > 0;

            var feed = await _engine.BuildHomeFeedAsync();

            HasMixes = Fill(Mixes, feed, FeedSectionKind.Mixes);
            HasBecauseYouListened = Fill(BecauseYouListened, feed, FeedSectionKind.BecauseYouListened);
            HasArtistRadios = Fill(ArtistRadios, feed, FeedSectionKind.ArtistRadios);
            _builtAt = DateTimeOffset.UtcNow;

            StatusText = feed.Count == 0
                ? "Послухайте кілька треків або вподобайте їх (♡) — і тут з'являться ваші мікси. А поки загляньте в жанри нижче."
                : string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = $"Не вдалося зібрати рекомендації: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }

        await popularTask;
    }

    /// <summary>History was imported: rebuild the feed next time it is shown (or now).</summary>
    public void Receive(LibraryUpdatedMessage message)
    {
        _builtAt = null;
        RefreshCommand.Execute(null);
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

    partial void OnSelectedPopularChanged(Track? value)
    {
        if (value is null)
        {
            return;
        }

        var index = Popular.IndexOf(value);
        SelectedPopular = null;
        _ = _player.PlayAsync(Popular.ToList(), index);
    }

    private async Task LoadPopularAsync()
    {
        try
        {
            Replace(Popular, await _charts.GetTopTracksAsync("ukraine", PopularCount));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The shelf is optional: without network or results it is simply hidden.
            System.Diagnostics.Debug.WriteLine($"Popular chart failed: {ex.Message}");
        }

        HasPopular = Popular.Count > 0;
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
        _ = _navigation.OpenPlaylistAsync(PlaylistRequest.FromPlaylist(value.Playlist));
    }

    // The chart is fetched only now, when the user actually opens the genre.
    [RelayCommand]
    private Task OpenGenreAsync(GenreTile tile) =>
        _navigation.OpenPlaylistAsync(new PlaylistRequest(
            $"Тренди: {tile.Name}",
            ThumbnailUrl: null,
            ct => _charts.GetTopTracksAsync(tile.Query, ChartLength, ct)));

    private static string CreateGreeting() => DateTime.Now.Hour switch
    {
        >= 5 and < 12 => "Доброго ранку",
        >= 12 and < 18 => "Доброго дня",
        _ => "Доброго вечора",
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
