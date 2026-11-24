using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Converters;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Playback;

namespace YtMusicPlayer.ViewModels;

/// <summary>
/// ViewModel for the main page: search, results and the player bar.
/// Holds UI state and commands; knows nothing about the actual controls.
/// </summary>
/// <remarks>
/// <c>[ObservableProperty]</c> and <c>[RelayCommand]</c> are source generators from
/// CommunityToolkit.Mvvm: they write the INotifyPropertyChanged and ICommand
/// boilerplate for us at compile time.
/// </remarks>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly ITrackSearchService _search;
    private readonly PlayerService _player;
    private readonly IDispatcher _dispatcher;
    private readonly IDispatcherTimer _progressTimer;
    private CancellationTokenSource? _searchCts;

    // Key under which the volume is remembered between app launches.
    private const string VolumeKey = "player.volume";

    // While the user drags the progress slider, the timer must not move it.
    private bool _isSeeking;

    public MainViewModel(ITrackSearchService search, PlayerService player)
    {
        _search = search;
        _player = player;

        // The ViewModel is created on the UI thread, so this is the UI dispatcher.
        _dispatcher = Dispatcher.GetForCurrentThread()
            ?? throw new InvalidOperationException("MainViewModel must be created on the UI thread.");

        SearchQuery = string.Empty;
        StatusText = "Введіть запит, щоб знайти музику.";
        PositionText = TimeFormatter.Format(TimeSpan.Zero);
        DurationText = TimeFormatter.Format(TimeSpan.Zero);
        DurationSeconds = 1;

        // Preferences = small key/value storage provided by MAUI on every platform.
        // Setting Volume here also applies it to the player (see OnVolumeChanged).
        Volume = Preferences.Default.Get(VolumeKey, 0.8);

        // Named handlers (not lambdas) so they can be unsubscribed in Dispose.
        _player.StateChanged += OnPlayerStateChanged;
        _player.Queue.CurrentChanged += OnCurrentTrackChanged;
        _player.PlaybackFailed += OnPlaybackFailed;

        // Polls the player position for the progress bar (MediaElement has no reliable push on every platform).
        _progressTimer = _dispatcher.CreateTimer();
        _progressTimer.Interval = TimeSpan.FromMilliseconds(500);
        _progressTimer.Tick += OnProgressTick;
        _progressTimer.Start();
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

    /// <summary>Track shown in the player bar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCurrentTrack))]
    public partial Track? CurrentTrack { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayPauseGlyph))]
    public partial bool IsPlaying { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShuffleOpacity))]
    public partial bool IsShuffled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RepeatGlyph), nameof(RepeatOpacity))]
    public partial RepeatMode RepeatMode { get; set; }

    /// <summary>Volume from 0.0 to 1.0, bound to the volume slider.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VolumeGlyph))]
    public partial double Volume { get; set; }

    [ObservableProperty]
    public partial double PositionSeconds { get; set; }

    [ObservableProperty]
    public partial double DurationSeconds { get; set; }

    [ObservableProperty]
    public partial string PositionText { get; set; }

    [ObservableProperty]
    public partial string DurationText { get; set; }

    public bool HasCurrentTrack => CurrentTrack is not null;

    public string PlayPauseGlyph => IsPlaying ? "⏸" : "▶";

    public string VolumeGlyph => Volume switch
    {
        0 => "🔇",
        < 0.5 => "🔉",
        _ => "🔊",
    };

    public string RepeatGlyph => RepeatMode == RepeatMode.One ? "🔂" : "🔁";

    // Inactive toggles are dimmed instead of using extra icons.
    public double ShuffleOpacity => IsShuffled ? 1 : 0.4;

    public double RepeatOpacity => RepeatMode == RepeatMode.Off ? 0.4 : 1;

    // Generates SearchCommand (the "Async" suffix is dropped automatically).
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

    [RelayCommand]
    private Task TogglePlayPauseAsync() => _player.TogglePlayPauseAsync();

    [RelayCommand]
    private Task NextAsync() => _player.NextAsync();

    [RelayCommand]
    private Task PreviousAsync() => _player.PreviousAsync();

    [RelayCommand]
    private void ToggleShuffle()
    {
        IsShuffled = !IsShuffled;
        _player.Queue.SetShuffle(IsShuffled);
    }

    [RelayCommand]
    private void CycleRepeat()
    {
        RepeatMode = RepeatMode switch
        {
            RepeatMode.Off => RepeatMode.All,
            RepeatMode.All => RepeatMode.One,
            _ => RepeatMode.Off,
        };
        _player.Queue.RepeatMode = RepeatMode;
    }

    [RelayCommand]
    private void SeekStarted() => _isSeeking = true;

    [RelayCommand]
    private async Task SeekCompletedAsync()
    {
        await _player.SeekAsync(TimeSpan.FromSeconds(PositionSeconds));
        _isSeeking = false;
    }

    // Generated partial method: runs whenever Volume changes.
    partial void OnVolumeChanged(double value)
    {
        _player.Volume = value;
        Preferences.Default.Set(VolumeKey, value);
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

    public void Dispose()
    {
        _progressTimer.Stop();
        _progressTimer.Tick -= OnProgressTick;
        _player.StateChanged -= OnPlayerStateChanged;
        _player.Queue.CurrentChanged -= OnCurrentTrackChanged;
        _player.PlaybackFailed -= OnPlaybackFailed;
        _searchCts?.Cancel();
        _searchCts?.Dispose();
    }

    private void OnPlayerStateChanged(object? sender, PlaybackState state) =>
        OnUi(() => IsPlaying = state is PlaybackState.Playing or PlaybackState.Loading);

    private void OnCurrentTrackChanged(object? sender, Track? track) =>
        OnUi(() => CurrentTrack = track);

    private void OnPlaybackFailed(object? sender, PlaybackErrorEventArgs e) =>
        OnUi(() => StatusText = $"Не вдалося відтворити «{e.Track.Title}»: {e.Error.Message}");

    private void OnProgressTick(object? sender, EventArgs e) => UpdateProgress();

    private void UpdateProgress()
    {
        if (_isSeeking || CurrentTrack is null)
        {
            return;
        }

        var duration = _player.Duration ?? CurrentTrack.Duration;
        DurationSeconds = Math.Max(1, duration.TotalSeconds);
        PositionSeconds = Math.Min(_player.Position.TotalSeconds, DurationSeconds);
        PositionText = TimeFormatter.Format(_player.Position);
        DurationText = TimeFormatter.Format(duration);
    }

    private void OnUi(Action action)
    {
        if (_dispatcher.IsDispatchRequired)
        {
            _dispatcher.Dispatch(action);
        }
        else
        {
            action();
        }
    }
}
