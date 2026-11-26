using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Resources.Strings;

namespace YtMusicPlayer.ViewModels;

/// <summary>One row of the history: a track with its time ("14:32") or its count ("12 times").</summary>
public sealed record HistoryItem(Track Track, string Detail);

/// <summary>Rows under one heading: a day ("Today", "Monday, 24 November") or a summary.</summary>
public sealed class HistoryGroup(string title, DateOnly? day) : ObservableCollection<HistoryItem>
{
    public string Title { get; } = title;

    public DateOnly? Day { get; } = day;
}

/// <summary>How the history is ordered.</summary>
public enum HistorySort
{
    Newest,
    Oldest,
    MostPlayed,
    Title,
    Artist,
}

/// <summary>
/// The full listening history: every play by day and time, or every track with how often it was
/// played, for a chosen period, with search. Plays from all synced devices are included.
/// </summary>
public sealed partial class HistoryViewModel : ObservableObject
{
    private const int PageSize = 200;
    private const int MaxTracks = 5000;

    private readonly IHistoryRepository _history;
    private readonly PlayerViewModel _player;
    private readonly TimeProvider _time;
    private DateTimeOffset? _lastLoaded;
    private bool _hasMore;
    private int _version;
    private readonly bool _ready;

    public HistoryViewModel(IHistoryRepository history, PlayerViewModel player, TimeProvider time)
    {
        _history = history;
        _player = player;
        _time = time;
        // Arrays, not collection expressions: the Windows interop generator wants concrete types (CsWinRT1032).
        Periods = new[] { AppResources.History_PeriodAll, AppResources.History_PeriodToday, AppResources.History_PeriodWeek, AppResources.History_PeriodMonth, AppResources.History_PeriodYear };
        Sorts = new[] { AppResources.History_SortNewest, AppResources.History_SortOldest, AppResources.History_SortMostPlayed, AppResources.History_SortTitle, AppResources.History_SortArtist };
        SelectedPeriod = Periods[0];
        SelectedSort = Sorts[0];
        SearchText = string.Empty;
        StatsText = string.Empty;
        StatusText = string.Empty;
        _ready = true;
    }

    public ObservableCollection<HistoryGroup> Groups { get; } = [];

    public IReadOnlyList<string> Periods { get; }

    public IReadOnlyList<string> Sorts { get; }

    [ObservableProperty]
    public partial string SelectedPeriod { get; set; }

    [ObservableProperty]
    public partial string SelectedSort { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; }

    /// <summary>"1,234 plays · 456 tracks · 78 h" for the period.</summary>
    [ObservableProperty]
    public partial string StatsText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string StatusText { get; set; }

    public bool HasStatus => StatusText.Length > 0;

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial HistoryItem? SelectedItem { get; set; }

    private HistorySort Sort => (HistorySort)Math.Max(0, Sorts.ToList().IndexOf(SelectedSort));

    private bool IsChronological => Sort is HistorySort.Newest or HistorySort.Oldest;

    private DateTimeOffset Since
    {
        get
        {
            var now = _time.GetLocalNow();
            return Array.IndexOf(Periods.ToArray(), SelectedPeriod) switch
            {
                1 => new DateTimeOffset(now.Date, now.Offset),
                2 => now.AddDays(-7),
                3 => now.AddDays(-30),
                4 => now.AddYears(-1),
                _ => DateTimeOffset.MinValue,
            };
        }
    }

    // Setting the first values in the constructor must not load yet: the page loads when it appears.
    partial void OnSelectedPeriodChanged(string value)
    {
        if (_ready)
        {
            ReloadCommand.Execute(null);
        }
    }

    partial void OnSelectedSortChanged(string value)
    {
        if (_ready)
        {
            ReloadCommand.Execute(null);
        }
    }

    // A cleared search box shows everything again (a typed search runs on Enter).
    partial void OnSearchTextChanged(string value)
    {
        if (_ready && value.Length == 0)
        {
            ReloadCommand.Execute(null);
        }
    }

    /// <summary>Loads from the start (page opened, filter or order changed).</summary>
    /// <remarks>A newer load may start while one runs; the version number makes the old one stop.</remarks>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ReloadAsync()
    {
        var version = ++_version;
        Groups.Clear();
        _lastLoaded = null;
        _hasMore = false;
        IsLoading = true;
        StatusText = string.Empty;
        try
        {
            var since = Since;
            // Worker threads: SQLite runs its "async" queries synchronously (see HomeViewModel).
            var stats = await Task.Run(() => _history.GetStatsAsync(since));
            if (version != _version)
            {
                return;
            }

            StatsText = stats.Plays == 0 ? string.Empty : FormatStats(stats);

            if (IsChronological)
            {
                await LoadPageAsync(version);
            }
            else
            {
                await LoadTracksAsync(version, since);
            }

            if (version == _version && Groups.Count == 0)
            {
                StatusText = string.IsNullOrWhiteSpace(SearchText) ? AppResources.History_Empty : AppResources.Search_NothingFound;
            }
        }
        finally
        {
            if (version == _version)
            {
                IsLoading = false;
            }
        }
    }

    /// <summary>The next page, when the list is scrolled near its end (chronological orders only).</summary>
    [RelayCommand]
    private async Task LoadMoreAsync()
    {
        if (!_hasMore || IsLoading || !IsChronological)
        {
            return;
        }

        IsLoading = true;
        try
        {
            await LoadPageAsync(_version);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task LoadPageAsync(int version)
    {
        var oldestFirst = Sort == HistorySort.Oldest;
        var query = new HistoryQuery(Since, Search(), PageSize, oldestFirst, _lastLoaded);
        var plays = await Task.Run(() => _history.GetPlaysAsync(query));
        if (version != _version)
        {
            return;
        }

        foreach (var play in plays)
        {
            var local = play.PlayedAt.ToLocalTime();
            var day = DateOnly.FromDateTime(local.DateTime);
            if (Groups.Count == 0 || Groups[^1].Day != day)
            {
                Groups.Add(new HistoryGroup(DayTitle(day), day));
            }

            Groups[^1].Add(new HistoryItem(play.Track, local.ToString("t", CultureInfo.CurrentCulture)));
        }

        _hasMore = plays.Count == PageSize;
        if (plays.Count > 0)
        {
            _lastLoaded = plays[^1].PlayedAt;
        }
    }

    private async Task LoadTracksAsync(int version, DateTimeOffset since)
    {
        var query = new HistoryQuery(since, Search(), MaxTracks);
        var counts = await Task.Run(() => _history.GetTrackCountsAsync(query));
        if (version != _version || counts.Count == 0)
        {
            return;
        }

        var compare = StringComparer.Create(CultureInfo.CurrentCulture, ignoreCase: true);
        IEnumerable<TrackPlayCount> ordered = Sort switch
        {
            HistorySort.Title => counts.OrderBy(c => c.Track.Title, compare),
            HistorySort.Artist => counts.OrderBy(c => c.Track.Artist, compare).ThenBy(c => c.Track.Title, compare),
            _ => counts,
        };

        var group = new HistoryGroup(Plural.Format(counts.Count, AppResources.History_TracksOneFormat, AppResources.History_TracksFewFormat, AppResources.History_TracksManyFormat), null);
        foreach (var count in ordered)
        {
            group.Add(new HistoryItem(count.Track, Plural.Format(count.PlayCount, AppResources.Count_TimesOneFormat, AppResources.Count_TimesFewFormat, AppResources.Count_TimesManyFormat)));
        }

        Groups.Add(group);
    }

    // A tap plays the list as shown, from the tapped row.
    partial void OnSelectedItemChanged(HistoryItem? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedItem = null;
        var items = Groups.SelectMany(g => g).ToList();
        _ = _player.PlayAsync(items.Select(i => i.Track).ToList(), items.IndexOf(value));
    }

    private string? Search() => string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim();

    private string DayTitle(DateOnly day)
    {
        var today = DateOnly.FromDateTime(_time.GetLocalNow().DateTime);
        if (day == today)
        {
            return AppResources.History_Today;
        }

        if (day == today.AddDays(-1))
        {
            return AppResources.History_Yesterday;
        }

        var format = day.Year == today.Year ? "dddd, d MMMM" : "dddd, d MMMM yyyy";
        var text = day.ToString(format, CultureInfo.CurrentCulture);
        return char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..];
    }

    private static string FormatStats(HistoryStats stats)
    {
        var plays = Plural.Format(stats.Plays, AppResources.History_PlaysOneFormat, AppResources.History_PlaysFewFormat, AppResources.History_PlaysManyFormat);
        var tracks = Plural.Format(stats.Tracks, AppResources.History_TracksOneFormat, AppResources.History_TracksFewFormat, AppResources.History_TracksManyFormat);
        var hours = Loc.Format(AppResources.History_HoursFormat, Math.Round(stats.Listened.TotalHours, stats.Listened.TotalHours < 10 ? 1 : 0));
        return $"{plays} · {tracks} · {hours}";
    }
}
