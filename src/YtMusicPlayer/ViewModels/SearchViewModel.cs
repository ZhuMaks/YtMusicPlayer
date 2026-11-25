using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Search;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Messages;
using YtMusicPlayer.Resources.Strings;

namespace YtMusicPlayer.ViewModels;

/// <summary>ViewModel for the search page: query, results, status.</summary>
public sealed partial class SearchViewModel : ObservableObject, IRecipient<LanguageChangedMessage>, IRecipient<LibrarySyncedMessage>, IDisposable
{
    // Older app versions kept the history here, as lines (a query never contains a line break).
    private const string LegacyHistoryKey = "search.history";

    private readonly ITrackSearchService _search;
    private readonly PlayerViewModel _player;
    private readonly ISearchHistoryRepository _historyStore;

    // In-memory copy for an instant UI; the repository keeps it (and syncs it to other devices).
    private RecentSearches _history = new();
    private CancellationTokenSource? _searchCts;

    public SearchViewModel(ITrackSearchService search, PlayerViewModel player, ISearchHistoryRepository historyStore)
    {
        _search = search;
        _player = player;
        _historyStore = historyStore;
        SearchQuery = string.Empty;
        StatusText = AppResources.Search_Prompt;

        WeakReferenceMessenger.Default.Register<LanguageChangedMessage>(this);
        WeakReferenceMessenger.Default.Register<LibrarySyncedMessage>(this);
        _ = LoadHistoryAsync();
    }

    // Another device may have searched or removed queries.
    public void Receive(LibrarySyncedMessage message) => _ = LoadHistoryAsync();

    // The status line is built in C#: say it again in the new language.
    public void Receive(LanguageChangedMessage message) =>
        StatusText = Results.Count == 0
            ? AppResources.Search_Prompt
            : Loc.Format(AppResources.Search_FoundFormat, Results.Count);

    /// <summary>Recent queries, shown while the search box is empty.</summary>
    public ObservableCollection<string> RecentSearches { get; } = [];

    /// <summary>True when the recent queries should be shown instead of results.</summary>
    public bool ShowHistory => SearchQuery.Length == 0 && RecentSearches.Count > 0;

    /// <summary>Search results.</summary>
    public ObservableCollection<Track> Results { get; } = [];

    /// <summary>Text in the search box.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowHistory))]
    public partial string SearchQuery { get; set; }

    /// <summary>Status or error message under the search box.</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; }

    /// <summary>True while a search request is running.</summary>
    [ObservableProperty]
    public partial bool IsSearching { get; set; }

    /// <summary>Item the user tapped in the results; starts playback.</summary>
    [ObservableProperty]
    public partial Track? SelectedTrack { get; set; }

    public void Dispose()
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
    }

    // No CanExecute on purpose: a control bound to a command is disabled while CanExecute
    // is false, so the search box would be disabled while it is empty - and could never be filled.
    [RelayCommand]
    private async Task SearchAsync()
    {
        if (IsSearching || string.IsNullOrWhiteSpace(SearchQuery))
        {
            return;
        }

        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;
        var query = SearchQuery.Trim();

        IsSearching = true;
        StatusText = Loc.Format(AppResources.Search_SearchingFormat, query);
        try
        {
            var tracks = await _search.SearchAsync(query, token);

            Results.Clear();
            foreach (var track in tracks)
            {
                Results.Add(track);
            }

            StatusText = tracks.Count == 0 ? AppResources.Search_NothingFound : Loc.Format(AppResources.Search_FoundFormat, tracks.Count);
            if (tracks.Count > 0)
            {
                _history.Add(query);
                RefreshHistory();
                await SaveAsync(() => _historyStore.AddAsync(query));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A newer search replaced this one.
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = Loc.Format(AppResources.Search_ErrorFormat, ex.Message);
        }
        finally
        {
            IsSearching = false;
        }
    }

    /// <summary>Searches a recent query again.</summary>
    [RelayCommand]
    private Task UseRecentAsync(string query)
    {
        SearchQuery = query;
        return SearchAsync();
    }

    [RelayCommand]
    private Task RemoveRecentAsync(string query)
    {
        _history.Remove(query);
        RefreshHistory();
        return SaveAsync(() => _historyStore.RemoveAsync(query));
    }

    [RelayCommand]
    private Task ClearHistoryAsync()
    {
        _history.Clear();
        RefreshHistory();
        return SaveAsync(() => _historyStore.ClearAsync());
    }

    // A cleared search box goes back to the start screen with the recent queries.
    partial void OnSearchQueryChanged(string value)
    {
        if (value.Length == 0)
        {
            _searchCts?.Cancel();
            Results.Clear();
            StatusText = AppResources.Search_Prompt;
        }
    }

    private async Task LoadHistoryAsync()
    {
        try
        {
            // One-time move from the old storage; oldest first, so the newest query ends up on top.
            var legacy = Preferences.Default.Get(LegacyHistoryKey, string.Empty);
            if (legacy.Length > 0)
            {
                foreach (var query in legacy.Split('\n').Reverse())
                {
                    await _historyStore.AddAsync(query);
                }

                Preferences.Default.Remove(LegacyHistoryKey);
            }

            _history = new RecentSearches(await _historyStore.GetRecentAsync());
            RefreshHistory();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The history is a convenience: without it search still works.
            System.Diagnostics.Debug.WriteLine($"[Search] Loading the history failed: {ex}");
        }
    }

    private static async Task SaveAsync(Func<Task> save)
    {
        try
        {
            await save();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"[Search] Saving the history failed: {ex}");
        }
    }

    private void RefreshHistory()
    {
        RecentSearches.Clear();
        foreach (var query in _history.Items)
        {
            RecentSearches.Add(query);
        }

        OnPropertyChanged(nameof(ShowHistory));
    }

    // Generated partial method: runs whenever SelectedTrack changes.
    partial void OnSelectedTrackChanged(Track? value)
    {
        if (value is null)
        {
            return;
        }

        // As in YouTube Music: the tapped song starts a radio of similar tracks ("Up next").
        _ = _player.StartRadioAsync(value);
        SelectedTrack = null;
    }
}
