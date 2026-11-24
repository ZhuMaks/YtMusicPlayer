using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Converters;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Playback;

namespace YtMusicPlayer.ViewModels;

/// <summary>
/// State and commands of the player bar. One instance for the whole app (singleton),
/// so every page shows the same player.
/// </summary>
public sealed partial class PlayerViewModel : ObservableObject, IDisposable
{
    // Key under which the volume is remembered between app launches.
    private const string VolumeKey = "player.volume";

    private readonly PlayerService _player;
    private readonly ILibraryRepository _library;
    private readonly IDispatcher _dispatcher;
    private readonly IDispatcherTimer _progressTimer;

    // While the user drags the progress slider, the timer must not move it.
    private bool _isSeeking;

    public PlayerViewModel(PlayerService player, ILibraryRepository library)
    {
        _player = player;
        _library = library;

        // Created on the UI thread (first resolved by a page), so this is the UI dispatcher.
        _dispatcher = Dispatcher.GetForCurrentThread()
            ?? throw new InvalidOperationException("PlayerViewModel must be created on the UI thread.");

        PositionText = TimeFormatter.Format(TimeSpan.Zero);
        DurationText = TimeFormatter.Format(TimeSpan.Zero);
        DurationSeconds = 1;
        ErrorText = string.Empty;

        // Preferences = small key/value storage provided by MAUI on every platform.
        // Setting Volume here also applies it to the player (see OnVolumeChanged).
        Volume = Preferences.Default.Get(VolumeKey, 0.8);

        // Named handlers (not lambdas) so they can be unsubscribed in Dispose.
        _player.StateChanged += OnPlayerStateChanged;
        _player.Queue.CurrentChanged += OnQueueCurrentChanged;
        _player.PlaybackFailed += OnPlaybackFailed;

        // Polls the player position for the progress bar.
        _progressTimer = _dispatcher.CreateTimer();
        _progressTimer.Interval = TimeSpan.FromMilliseconds(500);
        _progressTimer.Tick += OnProgressTick;
        _progressTimer.Start();
    }

    /// <summary>Raised after the user likes or unlikes a track (the library page refreshes).</summary>
    public event EventHandler? LibraryChanged;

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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LikeGlyph))]
    public partial bool IsLiked { get; set; }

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

    /// <summary>Last playback error, shown in the player bar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorText { get; set; }

    public bool HasCurrentTrack => CurrentTrack is not null;

    public bool HasError => ErrorText.Length > 0;

    public string PlayPauseGlyph => IsPlaying ? "⏸" : "▶";

    public string LikeGlyph => IsLiked ? "❤" : "♡";

    public string RepeatGlyph => RepeatMode == RepeatMode.One ? "🔂" : "🔁";

    public string VolumeGlyph => Volume switch
    {
        0 => "🔇",
        < 0.5 => "🔉",
        _ => "🔊",
    };

    // Inactive toggles are dimmed instead of using extra icons.
    public double ShuffleOpacity => IsShuffled ? 1 : 0.4;

    public double RepeatOpacity => RepeatMode == RepeatMode.Off ? 0.4 : 1;

    /// <summary>Plays <paramref name="tracks"/> starting at <paramref name="startIndex"/>.</summary>
    public Task PlayAsync(IReadOnlyList<Track> tracks, int startIndex)
    {
        ErrorText = string.Empty;
        return _player.PlayAsync(tracks, startIndex);
    }

    /// <summary>Turns shuffle on (used by "Shuffle play" buttons).</summary>
    public void EnableShuffle()
    {
        IsShuffled = true;
        _player.Queue.SetShuffle(true);
    }

    public void Dispose()
    {
        _progressTimer.Stop();
        _progressTimer.Tick -= OnProgressTick;
        _player.StateChanged -= OnPlayerStateChanged;
        _player.Queue.CurrentChanged -= OnQueueCurrentChanged;
        _player.PlaybackFailed -= OnPlaybackFailed;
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
    private async Task ToggleLikeAsync()
    {
        if (CurrentTrack is not { } track)
        {
            return;
        }

        // Optimistic update: the heart changes at once, the database catches up.
        IsLiked = !IsLiked;
        try
        {
            await _library.SetLikedAsync(track, IsLiked);
            LibraryChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            IsLiked = !IsLiked;
            ErrorText = $"Не вдалося зберегти вподобання: {ex.Message}";
        }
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

    private void OnQueueCurrentChanged(object? sender, Track? track) => OnUi(() =>
    {
        CurrentTrack = track;
        ErrorText = string.Empty;
        _ = OnTrackStartedAsync(track);
    });

    // Records the play in the history and shows whether the new track is liked.
    private async Task OnTrackStartedAsync(Track? track)
    {
        if (track is null)
        {
            return;
        }

        try
        {
            IsLiked = await _library.IsLikedAsync(track.Id);
            await _library.AddToHistoryAsync(track, DateTimeOffset.UtcNow);
            LibraryChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ErrorText = $"Помилка бібліотеки: {ex.Message}";
        }
    }

    private void OnPlayerStateChanged(object? sender, PlaybackState state) =>
        OnUi(() => IsPlaying = state is PlaybackState.Playing or PlaybackState.Loading);

    private void OnPlaybackFailed(object? sender, PlaybackErrorEventArgs e) =>
        OnUi(() => ErrorText = $"Не вдалося відтворити «{e.Track.Title}»: {e.Error.Message}");

    private void OnProgressTick(object? sender, EventArgs e)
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
