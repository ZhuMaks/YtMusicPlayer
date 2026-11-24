using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Recommendations;
using YtMusicPlayer.Services;

namespace YtMusicPlayer.ViewModels;

/// <summary>ViewModel for the home page: personal mixes, "because you listened", artist radios, genre charts.</summary>
public sealed partial class HomeViewModel : ObservableObject
{
    // The feed is rebuilt at most this often when the page re-appears (manual refresh always works).
    private static readonly TimeSpan s_autoRefreshInterval = TimeSpan.FromHours(3);

    private const int ChartLength = 50;

    private readonly RecommendationEngine _engine;
    private readonly IChartService _charts;
    private readonly INavigationService _navigation;
    private DateTimeOffset? _builtAt;

    public HomeViewModel(RecommendationEngine engine, IChartService charts, INavigationService navigation)
    {
        _engine = engine;
        _charts = charts;
        _navigation = navigation;
        StatusText = string.Empty;
        Greeting = CreateGreeting();
    }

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
        try
        {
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
