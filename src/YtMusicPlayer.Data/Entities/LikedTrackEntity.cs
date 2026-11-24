namespace YtMusicPlayer.Data.Entities;

/// <summary>A track in "Liked tracks".</summary>
public sealed class LikedTrackEntity
{
    public required string TrackId { get; set; }

    // UTC DateTime instead of DateTimeOffset: SQLite cannot ORDER BY DateTimeOffset in EF Core.
    public DateTime LikedAtUtc { get; set; }

    public TrackEntity Track { get; set; } = null!;
}
