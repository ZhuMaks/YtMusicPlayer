using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Maui.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Collections;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Search;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Messages;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.Services;

namespace YtMusicPlayer.ViewModels;

/// <summary>ViewModel for the search page: query, results, status.</summary>
public sealed partial class SearchViewModel : ObservableObject, IRecipient<LanguageChangedMessage>, IRecipient<LibrarySyncedMessage>, IDisposable
{
    // Older app versions kept the history here, as lines (a query never contains a line break).
    private const string LegacyHistoryKey = "search.history";

    private readonly ITrackSearchService _search;
    private readonly PlayerViewModel _player;
    private readonly ISearchHistoryRepository _historyStore;
    private readonly ISpeechToText _speech;
    private readonly IPlaylistSearchService _playlistSearch;
    private readonly PlaylistOpener _opener;
    private readonly ISearchViewCounts _searchViews;
    private readonly ViewCounts _viewCounts;

    // In-memory copy for an instant UI; the repository keeps it (and syncs it to other devices).
    private RecentSearches _history = new();
    private CancellationTokenSource? _searchCts;

    // Playlist cards above the tracks: enough to scroll through, few enough to load fast.
    private const int PlaylistResultCount = 12;

    public SearchViewModel(
        ITrackSearchService search,
        PlayerViewModel player,
        ISearchHistoryRepository historyStore,
        ISpeechToText speech,
        IPlaylistSearchService playlistSearch,
        PlaylistOpener opener,
        ISearchViewCounts searchViews,
        ViewCounts viewCounts)
    {
        _searchViews = searchViews;
        _viewCounts = viewCounts;
        _playlistSearch = playlistSearch;
        _opener = opener;
        _speech = speech;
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

    /// <summary>True while voice search listens; the mic button turns red.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MicIcon))]
    public partial bool IsListening { get; set; }

    public string MicIcon => IsListening ? "icon_mic_active.png" : "icon_mic.png";

    /// <summary>Recent queries, shown while the search box is empty.</summary>
    public ObservableCollection<string> RecentSearches { get; } = [];

    /// <summary>True when the recent queries should be shown instead of results.</summary>
    public bool ShowHistory => SearchQuery.Length == 0 && RecentSearches.Count > 0;

    /// <summary>Search results.</summary>
    public BulkObservableCollection<Track> Results { get; } = [];

    /// <summary>Public playlists matching the query (made by other people), shown above the tracks.</summary>
    public BulkObservableCollection<PlaylistInfo> PlaylistResults { get; } = [];

    [ObservableProperty]
    public partial bool HasPlaylistResults { get; set; }

    [ObservableProperty]
    public partial PlaylistInfo? SelectedPlaylist { get; set; }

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
        _speech.RecognitionResultUpdated -= OnSpeechUpdated;
        _speech.RecognitionResultCompleted -= OnSpeechCompleted;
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
            // Playlists are searched at the same time; if that fails, the tracks still show.
            var playlists = SearchPlaylistsAsync(query, token);
            var views = _searchViews.GetAsync(query, token);
            var tracks = await _search.SearchAsync(query, token);

            // The view counts of all results come with one more search request. They are handed
            // over before the rows appear (waiting a moment at most), so the rows don't each ask
            // for their own count; a late answer still fills them in when it comes.
            if (await Task.WhenAny(views, Task.Delay(1500, token)) == views)
            {
                _viewCounts.Remember(await views);
            }
            else
            {
                _ = views.ContinueWith(t => _viewCounts.Remember(t.Result), CancellationToken.None,
                    TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
            }

            Results.ReplaceAll(tracks);
            PlaylistResults.ReplaceAll(await playlists);

            HasPlaylistResults = PlaylistResults.Count > 0;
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

    private async Task<IReadOnlyList<PlaylistInfo>> SearchPlaylistsAsync(string query, CancellationToken token)
    {
        try
        {
            return await _playlistSearch.SearchPlaylistsAsync(query, PlaylistResultCount, token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"[Search] Playlist search failed: {ex.Message}");
            return [];
        }
    }

    /// <summary>
    /// Voice search: the words appear in the search box while the user speaks, and the search runs
    /// when they stop. A second tap stops listening.
    /// </summary>
    [RelayCommand]
    private async Task VoiceSearchAsync()
    {
        if (IsListening)
        {
            await _speech.StopListenAsync(CancellationToken.None);
            return;
        }

        try
        {
            if (!await _speech.RequestPermissions(CancellationToken.None))
            {
                StatusText = AppResources.Search_MicDenied;
                return;
            }

            IsListening = true;
            StatusText = AppResources.Search_Listening;
            _speech.RecognitionResultUpdated += OnSpeechUpdated;
            _speech.RecognitionResultCompleted += OnSpeechCompleted;

            // The app's language; song and artist names in other languages are usually recognized too.
            await _speech.StartListenAsync(
                new SpeechToTextOptions { Culture = CultureInfo.CurrentUICulture, ShouldReportPartialResults = true },
                CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StopVoiceSearch();
            StatusText = Loc.Format(AppResources.Search_VoiceErrorFormat, ex.Message);
        }
    }

    // The speech events come from the platform, possibly on another thread.
    private void OnSpeechUpdated(object? sender, SpeechToTextRecognitionResultUpdatedEventArgs e) =>
        MainThread.BeginInvokeOnMainThread(() => SearchQuery = e.RecognitionResult);

    private void OnSpeechCompleted(object? sender, SpeechToTextRecognitionResultCompletedEventArgs e) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            StopVoiceSearch();
            var text = e.RecognitionResult.Text?.Trim();
            if (e.RecognitionResult.IsSuccessful && !string.IsNullOrEmpty(text))
            {
                SearchQuery = text;
                SearchCommand.Execute(null);
            }
            else
            {
                StatusText = AppResources.Search_VoiceNothing;
            }
        });

    private void StopVoiceSearch()
    {
        _speech.RecognitionResultUpdated -= OnSpeechUpdated;
        _speech.RecognitionResultCompleted -= OnSpeechCompleted;
        IsListening = false;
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
            PlaylistResults.Clear();
            HasPlaylistResults = false;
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

    partial void OnSelectedPlaylistChanged(PlaylistInfo? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedPlaylist = null;
        _ = _opener.OpenAsync(value);
    }
}
