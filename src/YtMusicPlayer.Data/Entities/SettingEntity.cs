namespace YtMusicPlayer.Data.Entities;

/// <summary>A synced app setting; the time of the change decides which device's value wins.</summary>
public sealed class SettingEntity
{
    public required string Key { get; set; }

    public required string Value { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}
