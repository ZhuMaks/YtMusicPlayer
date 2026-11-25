namespace YtMusicPlayer.Data.Entities;

/// <summary>A track at a position in a playlist (many-to-many with an explicit order).</summary>
public sealed class PlaylistTrackEntity
{
    public int Id { get; set; }

    public required string PlaylistId { get; set; }

    public required string TrackId { get; set; }

    /// <summary>0-based order inside the playlist.</summary>
    public int Position { get; set; }

    public TrackEntity Track { get; set; } = null!;
}
