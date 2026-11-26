using YtMusicPlayer.Core.Abstractions;

namespace YtMusicPlayer.Core.Playback;

/// <summary>
/// Smooth transitions: each track fades in over its first moment and out over its last seconds,
/// and the sleep timer lowers the volume gradually before it pauses.
/// </summary>
/// <remarks>
/// The fade is worked out from the position on every tick (no state to get out of step): seeking
/// back from the end simply makes the track loud again. Platform players report the position only
/// every so often, so between reports it is estimated from the clock while playing.
/// </remarks>
public sealed class FadeController : IDisposable
{
    public static readonly TimeSpan FadeIn = TimeSpan.FromSeconds(1.5);
    public static readonly TimeSpan FadeOut = TimeSpan.FromSeconds(4);
    public static readonly TimeSpan SleepFade = TimeSpan.FromSeconds(30);

    // Tracks shorter than this are not faded at the end (it would be most of the track).
    private static readonly TimeSpan s_minLengthForFadeOut = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_tick = TimeSpan.FromMilliseconds(100);

    private readonly PlayerService _player;
    private readonly SleepTimer _sleepTimer;
    private readonly TimeProvider _time;
    private readonly ITimer _timer;
    private TimeSpan _lastPosition;
    private long _lastPositionStamp;

    public FadeController(PlayerService player, SleepTimer sleepTimer, TimeProvider time)
    {
        _player = player;
        _sleepTimer = sleepTimer;
        _time = time;
        _timer = time.CreateTimer(_ => Tick(), null, s_tick, s_tick);
        _player.Queue.CurrentChanged += OnCurrentChanged;
    }

    /// <summary>Fades at the start and end of tracks (a setting). The sleep timer always fades.</summary>
    public bool IsEnabled { get; set; } = true;

    public void Dispose()
    {
        _player.Queue.CurrentChanged -= OnCurrentChanged;
        _timer.Dispose();
    }

    /// <summary>The fade for a position in a track (1 = full volume).</summary>
    public static double TrackFade(TimeSpan position, TimeSpan? duration)
    {
        var fade = position < FadeIn ? position / FadeIn : 1;
        if (duration is { } length && length >= s_minLengthForFadeOut)
        {
            var left = length - position;
            if (left < FadeOut)
            {
                fade = Math.Min(fade, Math.Max(0, left / FadeOut));
            }
        }

        return Math.Clamp(fade, 0, 1);
    }

    /// <summary>The fade for the time the sleep timer has left (null: not counting).</summary>
    public static double SleepTimerFade(TimeSpan? remaining) =>
        remaining is { } left && left < SleepFade ? Math.Clamp(left / SleepFade, 0, 1) : 1;

    /// <summary>One step (the timer calls it; tests call it directly).</summary>
    public void Tick()
    {
        var fade = SleepTimerFade(_sleepTimer.Remaining);
        if (_player.State != PlaybackState.Playing)
        {
            // Paused or loading: the clock must not run ahead of the position meanwhile.
            _lastPosition = _player.Position;
            _lastPositionStamp = _time.GetTimestamp();
        }
        else if (IsEnabled)
        {
            fade = Math.Min(fade, TrackFade(EstimatedPosition(), _player.Duration));
        }

        // Only real changes reach the player (setting the volume is not free on Android).
        if (Math.Abs(_player.Fade - fade) > 0.005 || (fade == 1 && _player.Fade != 1))
        {
            _player.Fade = fade;
        }
    }

    // A new track starts silent and fades in (the first tick could come a moment too late).
    private void OnCurrentChanged(object? sender, Models.Track? track)
    {
        if (IsEnabled && track is not null)
        {
            _player.Fade = 0;
        }
    }

    private TimeSpan EstimatedPosition()
    {
        var reported = _player.Position;
        var now = _time.GetTimestamp();
        if (reported != _lastPosition)
        {
            _lastPosition = reported;
            _lastPositionStamp = now;
            return reported;
        }

        // Same value as last time: it has not been updated yet, so add the time that passed.
        var estimate = reported + _time.GetElapsedTime(_lastPositionStamp, now);
        return _player.Duration is { } length && estimate > length ? length : estimate;
    }
}
