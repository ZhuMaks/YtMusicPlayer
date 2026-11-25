namespace YtMusicPlayer.Data.Entities;

/// <summary>What a device was playing (one row per device).</summary>
public sealed class PlaybackSessionEntity
{
    public required string DeviceId { get; set; }

    public required string DeviceName { get; set; }

    /// <summary>Track ids separated by commas (YouTube ids never contain one); the current track first.</summary>
    public required string TrackIds { get; set; }

    public TimeSpan Position { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public IReadOnlyList<string> TrackIdList => TrackIds.Length == 0 ? [] : TrackIds.Split(',');
}
