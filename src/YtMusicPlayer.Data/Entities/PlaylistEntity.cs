namespace YtMusicPlayer.Data.Entities;

/// <summary>An own playlist of the user.</summary>
public sealed class PlaylistEntity
{
    /// <summary>Random id (GUID text): no need to ask the database for the next number.</summary>
    public required string Id { get; set; }

    public required string Name { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public List<PlaylistTrackEntity> Tracks { get; set; } = [];
}
