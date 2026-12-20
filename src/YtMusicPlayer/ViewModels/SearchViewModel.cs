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
    private readonly ISearchSuggestionService _suggest;

    // Suggestions while typing: a short pause first (no request per key), the newest typing wins.
    private static readonly TimeSpan s_suggestDelay = TimeSpan.FromMilliseconds(200);
    private CancellationTokenSource? _suggestCts;
    private int _suggestVersion;
    private bool _suppressSuggestions;

    // Arrow keys (Windows): which suggestion is in the box (-1: what was typed) and what was typed.
    private int _suggestionIndex = -1;
    private string _typed = string.Empty;
    private bool _browsingSuggestions;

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
        ViewCounts viewCounts,
        ISearchSuggestionService suggest)
    {
        _suggest = suggest;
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

    /// <summary>What to search for, while typing: own earlier queries first, then YouTube's.</summary>
    public ObservableCollection<SearchSuggestion> Suggestions { get; } = [];

    [ObservableProperty]
    public partial bool ShowSuggestions { get; set; }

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

        HideSuggestions();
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

            // The view counts of all results come with one more search request; the rows show at
            // once and the counts fill in when it answers (rows wait a moment before asking alone).
            _ = views.ContinueWith(t => _viewCounts.Remember(t.Result), CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);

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
            try
            {
                await StartListeningAsync(CultureInfo.CurrentUICulture);
            }
            catch (Exception ex) when ((uint)ex.HResult == LanguageNotSupported && CultureInfo.CurrentUICulture.Name != "en-US")
            {
                // Windows recognizes only some languages (not Ukrainian): English then, which still
                // catches most song and artist names.
                await StartListeningAsync(new CultureInfo("en-US"));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StopVoiceSearch();
            StatusText = await DescribeVoiceErrorAsync(ex);
        }
    }

    // Windows speech errors come as bare HRESULTs whose text Windows cannot find
    // ("The text associated with this error code could not be found").
    private const uint SpeechPrivacyNotAccepted = 0x80045509;
    private const uint LanguageNotSupported = 0x800455BC;

    private Task StartListeningAsync(CultureInfo culture) => _speech.StartListenAsync(
        new SpeechToTextOptions { Culture = culture, ShouldReportPartialResults = true },
        CancellationToken.None);

    private static async Task<string> DescribeVoiceErrorAsync(Exception ex)
    {
        // The toolkit reports it as E_ACCESSDENIED with "Online Speech Recognition Disabled in Privacy
        // Settings"; Windows itself as SPERR_SPEECH_PRIVACY_POLICY_NOT_ACCEPTED.
        if ((uint)ex.HResult == SpeechPrivacyNotAccepted
            || ex.Message.Contains("Privacy", StringComparison.OrdinalIgnoreCase))
        {
            // Windows only lets apps recognize speech with "Online speech recognition" turned on.
            try
            {
                await Launcher.Default.OpenAsync(new Uri("ms-settings:privacy-speech"));
            }
            catch (Exception launchError)
            {
                System.Diagnostics.Debug.WriteLine($"[Search] Opening the speech settings failed: {launchError.Message}");
            }

            return AppResources.Search_VoiceSpeechPrivacy;
        }

        // The code makes an unknown error searchable and shows up in a screenshot of it.
        return Loc.Format(AppResources.Search_VoiceErrorFormat, $"{ex.Message} (0x{ex.HResult:X8})");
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

    /// <summary>Searches a suggestion.</summary>
    [RelayCommand]
    private Task UseSuggestionAsync(string text)
    {
        _suppressSuggestions = true;
        try
        {
            SearchQuery = text;
        }
        finally
        {
            _suppressSuggestions = false;
        }

        return SearchAsync();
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
        if (_browsingSuggestions)
        {
            return;
        }

        _suggestionIndex = -1;
        _typed = value;
        if (value.Length == 0 || _suppressSuggestions)
        {
            HideSuggestions();
        }
        else
        {
            _ = UpdateSuggestionsAsync(value);
        }

        if (value.Length == 0)
        {
            _searchCts?.Cancel();
            Results.Clear();
            PlaylistResults.Clear();
            HasPlaylistResults = false;
            StatusText = AppResources.Search_Prompt;
        }
    }

    private async Task UpdateSuggestionsAsync(string text)
    {
        var version = ++_suggestVersion;
        _suggestCts?.Cancel();
        _suggestCts = new CancellationTokenSource();
        var token = _suggestCts.Token;

        // Own queries show at once; YouTube's join them after a short pause.
        // (YouTube's for the previous text stay while they still fit, so the list doesn't jump.)
        var stillFitting = Suggestions.Where(s => !s.IsOwn && s.Text.StartsWith(text.Trim(), StringComparison.OrdinalIgnoreCase)).Select(s => s.Text).ToList();
        Show(SearchSuggestions.Merge(text, _history.Items, stillFitting));
        try
        {
            await Task.Delay(s_suggestDelay, token);
            var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            var suggested = await _suggest.GetSuggestionsAsync(text, language, token);
            if (version == _suggestVersion)
            {
                Show(SearchSuggestions.Merge(text, _history.Items, suggested));
            }
        }
        catch (OperationCanceledException)
        {
            // Typed on, or searched.
        }
        catch (HttpRequestException)
        {
            // Offline: the own queries stay.
        }

        void Show(IReadOnlyList<SearchSuggestion> items)
        {
            if (version != _suggestVersion)
            {
                return;
            }

            Suggestions.Clear();
            foreach (var item in items)
            {
                Suggestions.Add(item);
            }

            ShowSuggestions = Suggestions.Count > 0;
        }
    }

    /// <summary>
    /// ↓ / ↑ in the search box: puts the next / previous suggestion into the box (as in a browser);
    /// above the first one the typed text comes back. Enter then searches what is in the box.
    /// </summary>
    /// <returns>False when there is nothing to move through (the key keeps its usual meaning).</returns>
    public bool MoveSuggestion(int step)
    {
        if (!ShowSuggestions || Suggestions.Count == 0)
        {
            return false;
        }

        var index = _suggestionIndex + step;
        if (index < -1)
        {
            index = Suggestions.Count - 1;
        }
        else if (index >= Suggestions.Count)
        {
            index = -1;
        }

        _suggestionIndex = index;
        _browsingSuggestions = true;
        try
        {
            SearchQuery = index < 0 ? _typed : Suggestions[index].Text;
        }
        finally
        {
            _browsingSuggestions = false;
        }

        return true;
    }

    /// <summary>Esc: closes the list, keeping the text.</summary>
    public bool CloseSuggestions()
    {
        if (!ShowSuggestions)
        {
            return false;
        }

        HideSuggestions();
        return true;
    }

    private void HideSuggestions()
    {
        _suggestionIndex = -1;
        _suggestVersion++;
        _suggestCts?.Cancel();
        ShowSuggestions = false;
        Suggestions.Clear();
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
