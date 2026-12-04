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

        foreach (var original in tracks.DistinctBy(t => t.Id))
        {
            if (existing.TryGetValue(original.Id, out var entity))
            {
                // A downloaded track carries the path of its saved cover. That path means nothing on
                // another device (the library is synced) or after the download is removed: only web
                // covers are kept in the library.
                var track = ForUpdate(original);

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
                db.Tracks.Add(TrackEntity.FromModel(ForNewRow(original)));
            }
        }
    }

    /// <summary>
    /// For updating a known track: a picture file on some device counts as "no cover", so the
    /// stored web cover stays (missing details never erase known ones).
    /// </summary>
    public static Track ForUpdate(Track track) => HasLocalCover(track) ? track with { ThumbnailUrl = null } : track;

    /// <summary>For a new track: YouTube's preview of the video instead of a picture file.</summary>
    public static Track ForNewRow(Track track) => HasLocalCover(track) ? track with { ThumbnailUrl = WebCover(track.Id) } : track;

    private static bool HasLocalCover(Track track) => track.ThumbnailUrl is { } url && !IsWebAddress(url);

    private static bool IsWebAddress(string url) =>
        url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase);

    // YouTube's preview of a video; a track id is a video id.
    private static string WebCover(string id) => "https://i.ytimg.com/vi/" + id + "/mqdefault.jpg";
}
