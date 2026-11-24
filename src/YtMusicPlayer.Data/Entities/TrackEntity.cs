using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Data.Entities;

/// <summary>Database row for a track. Shared by likes, history and (later) playlists.</summary>
/// <remarks>
/// Entities are separate from Core models on purpose: the database shape can change
/// (columns, keys, navigation properties) without touching the rest of the app.
/// </remarks>
public sealed class TrackEntity
{
    public required string Id { get; set; }

    public required string Title { get; set; }

    public required string Artist { get; set; }

    public TimeSpan Duration { get; set; }

    public string? ThumbnailUrl { get; set; }

    public string? Album { get; set; }

    public static TrackEntity FromModel(Track track) => new()
    {
        Id = track.Id,
        Title = track.Title,
        Artist = track.Artist,
        Duration = track.Duration,
        ThumbnailUrl = track.ThumbnailUrl,
        Album = track.Album,
    };

    public Track ToModel() => new(Id, Title, Artist, Duration, ThumbnailUrl, Album);

    /// <summary>Refreshes metadata (titles and covers can change on YouTube).</summary>
    public void UpdateFrom(Track track)
    {
        Title = track.Title;
        Artist = track.Artist;
        Duration = track.Duration;
        ThumbnailUrl = track.ThumbnailUrl;
        Album = track.Album;
    }
}
