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
public sealed partial class SearchViewModel : ObservableObject, IRecipient<LanguageChangedMessage>, IDisposable
{
    // Saved as lines in Preferences (a query never contains a line break).
    private const string HistoryKey = "search.history";

    private readonly ITrackSearchService _search;
    private readonly PlayerViewModel _player;
    private readonly RecentSearches _history;
    private CancellationTokenSource? _searchCts;

    public SearchViewModel(ITrackSearchService search, PlayerViewModel player)
    {
        _search = search;
        _player = player;
        SearchQuery = string.Empty;
        StatusText = AppResources.Search_Prompt;

        _history = new RecentSearches(Preferences.Default.Get(HistoryKey, string.Empty).Split('\n'));
        RefreshHistory();
        WeakReferenceMessenger.Default.Register(this);
    }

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
                SaveHistory();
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
    private void RemoveRecent(string query)
    {
        _history.Remove(query);
        SaveHistory();
    }

    [RelayCommand]
    private void ClearHistory()
    {
        _history.Clear();
        SaveHistory();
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

    private void SaveHistory()
    {
        Preferences.Default.Set(HistoryKey, string.Join('\n', _history.Items));
        RefreshHistory();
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
