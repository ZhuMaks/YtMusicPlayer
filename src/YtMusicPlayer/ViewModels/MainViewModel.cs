using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Core.Playback;

namespace YtMusicPlayer.ViewModels;

/// <summary>
/// ViewModel for the main page. Holds UI state and commands; knows nothing about
/// the actual controls, so it can be unit-tested without the UI.
/// </summary>
/// <remarks>
/// <c>[ObservableProperty]</c> and <c>[RelayCommand]</c> are source generators from
/// CommunityToolkit.Mvvm: they write the INotifyPropertyChanged and ICommand
/// boilerplate for us at compile time.
/// </remarks>
public partial class MainViewModel : ObservableObject
{
    private readonly PlaybackQueue _queue;

    public MainViewModel(PlaybackQueue queue)
    {
        _queue = queue;
        SearchQuery = string.Empty;
        StatusText = "Введіть запит, щоб знайти музику.";
    }

    /// <summary>Text in the search box. Re-evaluates whether Search can run.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand))]
    public partial string SearchQuery { get; set; }

    /// <summary>Status message shown under the search box.</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; }

    // Generates SearchCommand (the "Async" suffix is dropped automatically).
    [RelayCommand(CanExecute = nameof(CanSearch))]
    private Task SearchAsync()
    {
        // Real search via YouTube Music arrives in the next stage.
        StatusText = $"Пошук «{SearchQuery.Trim()}» з'явиться на наступному етапі. "
            + $"Треків у черзі: {_queue.Tracks.Count}.";
        return Task.CompletedTask;
    }

    private bool CanSearch() => !string.IsNullOrWhiteSpace(SearchQuery);
}
