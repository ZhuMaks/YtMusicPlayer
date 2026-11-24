namespace YtMusicPlayer.Data.Entities;

/// <summary>One play of a track. Raw material for "Recently played" and recommendations.</summary>
public sealed class HistoryEntryEntity
{
    public int Id { get; set; }

    public required string TrackId { get; set; }

    public DateTime PlayedAtUtc { get; set; }

    /// <summary>Played in the app or imported; imports can be replaced or removed as a whole.</summary>
    public PlaySource Source { get; set; }

    public TrackEntity Track { get; set; } = null!;
}
