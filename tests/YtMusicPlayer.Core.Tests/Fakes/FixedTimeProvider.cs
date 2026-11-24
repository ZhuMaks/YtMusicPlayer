namespace YtMusicPlayer.Core.Tests.Fakes;

/// <summary>A clock that always shows the same moment (settable).</summary>
internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;

    // UTC, so "time of day" in tests does not depend on the machine's time zone.
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
