using Microsoft.EntityFrameworkCore;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Data.Entities;

namespace YtMusicPlayer.Data;

/// <summary>Shared "insert or update" of track rows for the repositories.</summary>
internal static class TrackStore
{
    /// <summary>Adds missing tracks and refreshes known ones (titles and covers change on YouTube).</summary>
    public static async Task UpsertAsync(LibraryDbContext db, IReadOnlyCollection<Track> tracks, CancellationToken cancellationToken)
    {
        var ids = tracks.Select(t => t.Id).Distinct().ToList();

        // One query for all known tracks instead of one per track.
        var existing = await db.Tracks.Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, cancellationToken);

        foreach (var track in tracks.DistinctBy(t => t.Id))
        {
            if (existing.TryGetValue(track.Id, out var entity))
            {
                // Missing details (unknown duration, no cover, no album) never erase known ones.
                entity.UpdateFrom(track with
                {
                    Duration = track.Duration == TimeSpan.Zero ? entity.Duration : track.Duration,
                    ThumbnailUrl = track.ThumbnailUrl ?? entity.ThumbnailUrl,
                    Album = track.Album ?? entity.Album,
                });
            }
            else
            {
                db.Tracks.Add(TrackEntity.FromModel(track));
            }
        }
    }
}
