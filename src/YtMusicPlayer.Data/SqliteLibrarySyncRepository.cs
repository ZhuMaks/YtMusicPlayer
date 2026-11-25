using Microsoft.EntityFrameworkCore;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.Data.Entities;

namespace YtMusicPlayer.Data;

/// <summary><see cref="ILibrarySyncRepository"/> over the local SQLite database.</summary>
/// <remarks>
/// Merging does not raise <see cref="LibraryChangeNotifier.Changed"/>: these changes came from the
/// cloud, and announcing them would only start another sync.
/// </remarks>
public sealed class SqliteLibrarySyncRepository(IDbContextFactory<LibraryDbContext> contextFactory) : ILibrarySyncRepository
{
    /// <summary>
    /// How many of the latest plays are synced. Enough for "Recently played" and recommendations,
    /// while the cloud file stays small; older plays stay on the device where they happened.
    /// </summary>
    internal const int HistoryLimit = 3000;

    public async Task<LibrarySnapshot> ExportAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await ExportAsync(db, HistoryLimit, cancellationToken);
    }

    public async Task<bool> MergeAsync(LibrarySnapshot remote, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(remote);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // One transaction: either the whole merge is saved or nothing (e.g. if the app is killed half-way).
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // History is only ever added to, so it is merged separately (see AddMissingPlaysAsync).
        var local = await ExportAsync(db, historyLimit: 0, cancellationToken);
        var merged = LibrarySnapshotMerger.Merge(local, remote with { History = [] });

        // Tracks first: likes, playlist entries and plays refer to them (foreign keys).
        var tracks = await db.Tracks.ToDictionaryAsync(t => t.Id, StringComparer.Ordinal, cancellationToken);
        var changed = UpsertTracks(db, tracks, remote.Tracks);
        changed |= await ApplyLikesAsync(db, tracks, merged.Likes, cancellationToken);
        changed |= await ApplyPlaylistsAsync(db, tracks, merged.Playlists, cancellationToken);
        await ApplyTombstonesAsync(db, merged.Tombstones, cancellationToken);
        changed |= await AddMissingPlaysAsync(db, tracks, remote.History, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return changed;
    }

    private static async Task<LibrarySnapshot> ExportAsync(LibraryDbContext db, int historyLimit, CancellationToken cancellationToken)
    {
        var likes = await db.LikedTracks
            .AsNoTracking()
            .Select(l => new { l.TrackId, l.LikedAtUtc })
            .ToListAsync(cancellationToken);

        var playlists = await db.Playlists.AsNoTracking().ToListAsync(cancellationToken);
        var entries = (await db.PlaylistTracks
                .AsNoTracking()
                .Select(t => new { t.PlaylistId, t.TrackId, t.Position })
                .ToListAsync(cancellationToken))
            .GroupBy(t => t.PlaylistId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(t => t.Position).Select(t => t.TrackId).ToList(), StringComparer.Ordinal);

        var history = await db.History
            .AsNoTracking()
            .OrderByDescending(h => h.PlayedAtUtc)
            .Take(historyLimit)
            .Select(h => new { h.TrackId, h.PlayedAtUtc })
            .ToListAsync(cancellationToken);

        var tombstones = await db.SyncTombstones.AsNoTracking().ToListAsync(cancellationToken);

        var snapshot = new LibrarySnapshot
        {
            Likes = likes
                .Select(l => new SyncedLike(l.TrackId, Utc(l.LikedAtUtc)))
                .OrderBy(l => l.TrackId, StringComparer.Ordinal)
                .ToList(),
            Playlists = playlists
                .Select(p => new SyncedPlaylist(p.Id, p.Name, Utc(p.CreatedAtUtc), Utc(p.UpdatedAtUtc), entries.GetValueOrDefault(p.Id) ?? []))
                .OrderBy(p => p.Id, StringComparer.Ordinal)
                .ToList(),
            History = history
                .Select(h => new SyncedPlay(h.TrackId, Utc(h.PlayedAtUtc)))
                .OrderByDescending(h => h.PlayedAtUtc)
                .ThenBy(h => h.TrackId, StringComparer.Ordinal)
                .ToList(),
            Tombstones = tombstones
                .Select(t => new SyncTombstone(t.Kind, t.ItemId, Utc(t.DeletedAtUtc)))
                .OrderBy(t => t.Kind)
                .ThenBy(t => t.Id, StringComparer.Ordinal)
                .ToList(),
        };

        // Only the tracks the snapshot refers to.
        var used = snapshot.Likes.Select(l => l.TrackId)
            .Concat(snapshot.Playlists.SelectMany(p => p.TrackIds))
            .Concat(snapshot.History.Select(h => h.TrackId))
            .ToHashSet(StringComparer.Ordinal);
        var allTracks = await db.Tracks.AsNoTracking().ToListAsync(cancellationToken);

        return snapshot with
        {
            Tracks = allTracks
                .Where(t => used.Contains(t.Id))
                .Select(t => t.ToModel())
                .OrderBy(t => t.Id, StringComparer.Ordinal)
                .ToList(),
        };
    }

    // SQLite keeps no time zone, so EF reads dates back as "Unspecified"; they are all UTC.
    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    // The cloud copy of the metadata wins, but missing details never erase known ones.
    private static bool UpsertTracks(LibraryDbContext db, Dictionary<string, TrackEntity> known, IEnumerable<Track> remote)
    {
        var changed = false;
        foreach (var track in remote)
        {
            if (known.TryGetValue(track.Id, out var entity))
            {
                var current = entity.ToModel();
                var updated = track with
                {
                    Duration = track.Duration == TimeSpan.Zero ? current.Duration : track.Duration,
                    ThumbnailUrl = track.ThumbnailUrl ?? current.ThumbnailUrl,
                    Album = track.Album ?? current.Album,
                };

                // Records compare by value, so this is "did any field change".
                if (updated != current)
                {
                    entity.UpdateFrom(updated);
                    changed = true;
                }
            }
            else
            {
                var added = TrackEntity.FromModel(track);
                db.Tracks.Add(added);
                known[track.Id] = added;
                changed = true;
            }
        }

        return changed;
    }

    private static async Task<bool> ApplyLikesAsync(LibraryDbContext db, Dictionary<string, TrackEntity> tracks, IReadOnlyList<SyncedLike> likes, CancellationToken cancellationToken)
    {
        var changed = false;
        var wanted = likes.ToDictionary(l => l.TrackId, StringComparer.Ordinal);

        foreach (var like in await db.LikedTracks.ToListAsync(cancellationToken))
        {
            if (!wanted.Remove(like.TrackId, out var merged))
            {
                db.LikedTracks.Remove(like);
                changed = true;
            }
            else if (like.LikedAtUtc != merged.LikedAtUtc)
            {
                like.LikedAtUtc = merged.LikedAtUtc;
                changed = true;
            }
        }

        // What is left are likes made on another device.
        foreach (var like in wanted.Values.Where(l => tracks.ContainsKey(l.TrackId)))
        {
            db.LikedTracks.Add(new LikedTrackEntity { TrackId = like.TrackId, LikedAtUtc = like.LikedAtUtc });
            changed = true;
        }

        return changed;
    }

    private static async Task<bool> ApplyPlaylistsAsync(LibraryDbContext db, Dictionary<string, TrackEntity> tracks, IReadOnlyList<SyncedPlaylist> playlists, CancellationToken cancellationToken)
    {
        var changed = false;
        var wanted = playlists.ToDictionary(p => p.Id, StringComparer.Ordinal);

        foreach (var playlist in await db.Playlists.Include(p => p.Tracks).ToListAsync(cancellationToken))
        {
            if (!wanted.Remove(playlist.Id, out var merged))
            {
                // Deleted on another device (the entries go with it: cascade delete).
                db.Playlists.Remove(playlist);
                changed = true;
                continue;
            }

            var trackIds = playlist.Tracks.OrderBy(t => t.Position).Select(t => t.TrackId);
            if (playlist.Name == merged.Name && playlist.UpdatedAtUtc == merged.UpdatedAtUtc && trackIds.SequenceEqual(merged.TrackIds))
            {
                continue;
            }

            // The newer version wins as a whole: same name, same tracks, same order.
            playlist.Name = merged.Name;
            playlist.CreatedAtUtc = merged.CreatedAtUtc;
            playlist.UpdatedAtUtc = merged.UpdatedAtUtc;
            db.PlaylistTracks.RemoveRange(playlist.Tracks);
            playlist.Tracks.Clear();
            AddEntries(playlist, merged.TrackIds, tracks);
            changed = true;
        }

        // Playlists created on another device.
        foreach (var merged in wanted.Values)
        {
            var playlist = new PlaylistEntity
            {
                Id = merged.Id,
                Name = merged.Name,
                CreatedAtUtc = merged.CreatedAtUtc,
                UpdatedAtUtc = merged.UpdatedAtUtc,
            };
            AddEntries(playlist, merged.TrackIds, tracks);
            db.Playlists.Add(playlist);
            changed = true;
        }

        return changed;
    }

    private static void AddEntries(PlaylistEntity playlist, IEnumerable<string> trackIds, Dictionary<string, TrackEntity> tracks)
    {
        var position = 0;
        foreach (var trackId in trackIds.Where(tracks.ContainsKey).Distinct(StringComparer.Ordinal))
        {
            playlist.Tracks.Add(new PlaylistTrackEntity { PlaylistId = playlist.Id, TrackId = trackId, Position = position++ });
        }
    }

    // Deletion markers are bookkeeping: changing them changes nothing the user sees.
    private static async Task ApplyTombstonesAsync(LibraryDbContext db, IReadOnlyList<SyncTombstone> tombstones, CancellationToken cancellationToken)
    {
        var wanted = tombstones.ToDictionary(t => (t.Kind, t.Id));

        foreach (var tombstone in await db.SyncTombstones.ToListAsync(cancellationToken))
        {
            if (!wanted.Remove((tombstone.Kind, tombstone.ItemId), out var merged))
            {
                db.SyncTombstones.Remove(tombstone);
            }
            else if (tombstone.DeletedAtUtc != merged.DeletedAtUtc)
            {
                tombstone.DeletedAtUtc = merged.DeletedAtUtc;
            }
        }

        foreach (var merged in wanted.Values)
        {
            db.SyncTombstones.Add(new SyncTombstoneEntity { Kind = merged.Kind, ItemId = merged.Id, DeletedAtUtc = merged.DeletedAtUtc });
        }
    }

    private static async Task<bool> AddMissingPlaysAsync(LibraryDbContext db, Dictionary<string, TrackEntity> tracks, IReadOnlyList<SyncedPlay> plays, CancellationToken cancellationToken)
    {
        if (plays.Count == 0)
        {
            return false;
        }

        // Only the local plays from the same period can be duplicates.
        var oldest = plays.Min(p => p.PlayedAtUtc);
        var known = (await db.History
                .Where(h => h.PlayedAtUtc >= oldest)
                .Select(h => new { h.TrackId, h.PlayedAtUtc })
                .ToListAsync(cancellationToken))
            .Select(h => (h.TrackId, h.PlayedAtUtc))
            .ToHashSet();

        var changed = false;
        foreach (var play in plays)
        {
            if (tracks.ContainsKey(play.TrackId) && known.Add((play.TrackId, play.PlayedAtUtc)))
            {
                db.History.Add(new HistoryEntryEntity { TrackId = play.TrackId, PlayedAtUtc = play.PlayedAtUtc });
                changed = true;
            }
        }

        return changed;
    }
}
