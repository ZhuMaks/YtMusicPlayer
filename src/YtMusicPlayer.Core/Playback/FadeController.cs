namespace YtMusicPlayer.Core.Playback;

/// <summary>
/// The sleep timer lowers the volume gradually over its last seconds, so the music does not
/// stop abruptly while the user falls asleep.
/// </summary>
/// <remarks>
/// Tracks used to fade in and out here too ("smooth transitions"). That changed the volume up to
/// ten times a second around every track change, which on Android repeatedly made the app stop
/// responding there, and it was hardly used - so it was removed. What is left only works while the
/// sleep timer counts down; the rest of the time the fade stays at 1 and nothing is sent.
/// </remarks>
public sealed class FadeController : IDisposable
{
    public static readonly TimeSpan SleepFade = TimeSpan.FromSeconds(30);

    // Four steps a second over 30 s: smooth enough for a slow fade, and few volume changes.
    private static readonly TimeSpan s_tick = TimeSpan.FromMilliseconds(250);
    private const double MinStep = 0.02;

    private readonly PlayerService _player;
    private readonly SleepTimer _sleepTimer;
    private readonly ITimer _timer;

    public FadeController(PlayerService player, SleepTimer sleepTimer, TimeProvider time)
    {
        _player = player;
        _sleepTimer = sleepTimer;
        _timer = time.CreateTimer(_ => Tick(), null, s_tick, s_tick);
    }

    public void Dispose() => _timer.Dispose();

    /// <summary>The fade for the time the sleep timer has left (null: not counting).</summary>
    public static double SleepTimerFade(TimeSpan? remaining) =>
        remaining is { } left && left < SleepFade ? Math.Clamp(left / SleepFade, 0, 1) : 1;

    /// <summary>One step (the timer calls it; tests call it directly).</summary>
    public void Tick()
    {
        var fade = SleepTimerFade(_sleepTimer.Remaining);

        // Only real changes reach the player (setting the volume is not free on Android).
        if (Math.Abs(_player.Fade - fade) >= MinStep || (fade is 0 or 1 && _player.Fade != fade))
        {
            _player.Fade = fade;
        }
    }
}
