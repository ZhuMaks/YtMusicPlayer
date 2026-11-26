namespace YtMusicPlayer.Core.Playback;

/// <summary>Pauses the music after a while, or at the end of the current track ("sleep timer").</summary>
public sealed class SleepTimer : IDisposable
{
    private readonly PlayerService _player;
    private readonly TimeProvider _time;
    private readonly Lock _lock = new();
    private ITimer? _timer;

    public SleepTimer(PlayerService player, TimeProvider time)
    {
        _player = player;
        _time = time;
        _player.StoppedAfterTrack += OnStoppedAfterTrack;
    }

    /// <summary>Raised when the timer is set, cancelled or goes off. May be raised on a background thread.</summary>
    public event EventHandler? Changed;

    /// <summary>When the music will be paused, or null.</summary>
    public DateTimeOffset? EndsAt { get; private set; }

    /// <summary>True when the music stops after the current track.</summary>
    public bool StopsAtEndOfTrack => _player.StopAfterCurrentTrack;

    public bool IsActive => EndsAt is not null || StopsAtEndOfTrack;

    /// <summary>Time left (zero when it is about to go off), or null when the timer is not counting.</summary>
    public TimeSpan? Remaining => EndsAt is { } endsAt
        ? TimeSpan.FromTicks(Math.Max(0, (endsAt - _time.GetUtcNow()).Ticks))
        : null;

    /// <summary>Pauses the music after <paramref name="duration"/> (replaces any running timer).</summary>
    public void Start(TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);

        lock (_lock)
        {
            ResetLocked();
            EndsAt = _time.GetUtcNow() + duration;
            _timer = _time.CreateTimer(_ => GoOff(), null, duration, Timeout.InfiniteTimeSpan);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Stops the music when the current track ends.</summary>
    public void StartEndOfTrack()
    {
        lock (_lock)
        {
            ResetLocked();
            _player.StopAfterCurrentTrack = true;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Cancel()
    {
        lock (_lock)
        {
            ResetLocked();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _player.StoppedAfterTrack -= OnStoppedAfterTrack;
        lock (_lock)
        {
            ResetLocked();
        }
    }

    private void GoOff()
    {
        lock (_lock)
        {
            ResetLocked();
        }

        _player.Pause();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnStoppedAfterTrack(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);

    private void ResetLocked()
    {
        _timer?.Dispose();
        _timer = null;
        EndsAt = null;
        _player.StopAfterCurrentTrack = false;
    }
}
