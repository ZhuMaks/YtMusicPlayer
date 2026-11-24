using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Core.Recommendations;
using YtMusicPlayer.Services;

namespace YtMusicPlayer.ViewModels;

/// <summary>ViewModel for the home page: the personal feed of mixes and radios.</summary>
public sealed partial class HomeViewModel : ObservableObject
{
    // The feed is rebuilt at most this often when the page re-appears (manual refresh always works).
    private static readonly TimeSpan s_autoRefreshInterval = TimeSpan.FromHours(3);

    private readonly RecommendationEngine _engine;
    private readonly INavigationService _navigation;
    private DateTimeOffset? _builtAt;

    public HomeViewModel(RecommendationEngine engine, INavigationService navigation)
    {
        _engine = engine;
        _navigation = navigation;
        StatusText = string.Empty;
    }

    /// <summary>Daily Mixes and Discover Mix.</summary>
    public ObservableCollection<MixCard> Mixes { get; } = [];

    /// <summary>Artist radio stations.</summary>
    public ObservableCollection<MixCard> ArtistRadios { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMixes))]
    public partial int MixCount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasArtistRadios))]
    public partial int ArtistRadioCount { get; set; }

    public bool HasMixes => MixCount > 0;

    public bool HasArtistRadios => ArtistRadioCount > 0;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string StatusText { get; set; }

    public bool HasStatus => StatusText.Length > 0;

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

            Fill(Mixes, feed, FeedSectionKind.Mixes);
            Fill(ArtistRadios, feed, FeedSectionKind.ArtistRadios);
            MixCount = Mixes.Count;
            ArtistRadioCount = ArtistRadios.Count;
            _builtAt = DateTimeOffset.UtcNow;

            StatusText = feed.Count == 0
                ? "Послухайте кілька треків або вподобайте їх (♡) — і тут з'являться ваші Daily Mix та радіо."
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
        _ = _navigation.OpenPlaylistAsync(value.Playlist);
    }

    private static void Fill(ObservableCollection<MixCard> target, IReadOnlyList<FeedSection> feed, FeedSectionKind kind)
    {
        target.Clear();
        foreach (var playlist in feed.Where(s => s.Kind == kind).SelectMany(s => s.Playlists))
        {
            target.Add(MixCard.From(playlist));
        }
    }
}
