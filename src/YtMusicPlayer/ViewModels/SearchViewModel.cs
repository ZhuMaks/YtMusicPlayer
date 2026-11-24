using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.ViewModels;

/// <summary>ViewModel for the search page: query, results, status.</summary>
public sealed partial class SearchViewModel : ObservableObject, IDisposable
{
    private readonly ITrackSearchService _search;
    private readonly PlayerViewModel _player;
    private CancellationTokenSource? _searchCts;

    public SearchViewModel(ITrackSearchService search, PlayerViewModel player)
    {
        _search = search;
        _player = player;
        SearchQuery = string.Empty;
        StatusText = "Введіть запит, щоб знайти музику.";
    }

    /// <summary>Search results.</summary>
    public ObservableCollection<Track> Results { get; } = [];

    /// <summary>Text in the search box.</summary>
    [ObservableProperty]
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
        StatusText = $"Шукаю «{query}»…";
        try
        {
            var tracks = await _search.SearchAsync(query, token);

            Results.Clear();
            foreach (var track in tracks)
            {
                Results.Add(track);
            }

            StatusText = tracks.Count == 0 ? "Нічого не знайдено." : $"Знайдено треків: {tracks.Count}";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A newer search replaced this one.
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = $"Помилка пошуку: {ex.Message}";
        }
        finally
        {
            IsSearching = false;
        }
    }

    // Generated partial method: runs whenever SelectedTrack changes.
    partial void OnSelectedTrackChanged(Track? value)
    {
        if (value is null)
        {
            return;
        }

        // Play the tapped track; the rest of the results become the queue.
        _ = _player.PlayAsync(Results.ToList(), Results.IndexOf(value));
        SelectedTrack = null;
    }
}
