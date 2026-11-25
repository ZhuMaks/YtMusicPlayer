using Microsoft.EntityFrameworkCore;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.Data.Entities;

namespace YtMusicPlayer.Data;

/// <summary><see cref="ILibraryRepository"/> stored in a local SQLite database.</summary>
/// <remarks>
/// A short-lived DbContext is created per operation from a factory: DbContext is not
/// thread-safe, and in a desktop/mobile app there is no request scope to own it.
/// </remarks>
public sealed class SqliteLibraryRepository(IDbContextFactory<LibraryDbContext> contextFactory, LibraryChangeNotifier changes) : ILibraryRepository
{
    public async Task<bool> IsLikedAsync(string trackId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.LikedTracks.AnyAsync(l => l.TrackId == trackId, cancellationToken);
    }

    public async Task SetLikedAsync(Track track, bool isLiked, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(track);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await db.LikedTracks.FindAsync([track.Id], cancellationToken);

        var now = DateTime.UtcNow;
        if (isLiked && existing is null)
        {
            await UpsertTrackAsync(db, track, cancellationToken);
            db.LikedTracks.Add(new LikedTrackEntity { TrackId = track.Id, LikedAtUtc = now });
            await Tombstones.ClearAsync(db, SyncItemKind.Like, track.Id, cancellationToken);
        }
        else if (!isLiked && existing is not null)
        {
            db.LikedTracks.Remove(existing);
            await Tombstones.MarkDeletedAsync(db, SyncItemKind.Like, track.Id, now, cancellationToken);
        }
        else
        {
            return; // already in the requested state
        }

        await db.SaveChangesAsync(cancellationToken);
        changes.NotifyChanged();
    }

    public async Task<IReadOnlyList<Track>> GetLikedTracksAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var tracks = await db.LikedTracks
            .AsNoTracking()
            .OrderByDescending(l => l.LikedAtUtc)
            .Select(l => l.Track)
            .ToListAsync(cancellationToken);

        return tracks.Select(t => t.ToModel()).ToList();
    }

    public async Task AddToHistoryAsync(Track track, DateTimeOffset playedAt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(track);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await UpsertTrackAsync(db, track, cancellationToken);
        db.History.Add(new HistoryEntryEntity { TrackId = track.Id, PlayedAtUtc = playedAt.UtcDateTime });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PlayRecord>> GetPlaysAsync(DateTimeOffset since, int max, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(max);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var sinceUtc = since.UtcDateTime;
        var rows = await db.History
            .AsNoTracking()
            .Where(h => h.PlayedAtUtc >= sinceUtc)
            .OrderByDescending(h => h.PlayedAtUtc)
            .Take(max)
            .Select(h => new { h.Track, h.PlayedAtUtc })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new PlayRecord(r.Track.ToModel(), new DateTimeOffset(DateTime.SpecifyKind(r.PlayedAtUtc, DateTimeKind.Utc))))
            .ToList();
    }

    public async Task<IReadOnlyList<TrackPlayCount>> GetMostPlayedAsync(DateTimeOffset since, int count, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var sinceUtc = since.UtcDateTime;

        // GROUP BY + COUNT runs in SQLite; only the top rows come back to the app.
        var counts = await db.History
            .Where(h => h.PlayedAtUtc >= sinceUtc)
            .GroupBy(h => h.TrackId)
            .Select(g => new { TrackId = g.Key, Plays = g.Count(), LastPlayed = g.Max(h => h.PlayedAtUtc) })
            .OrderByDescending(x => x.Plays)
            .ThenByDescending(x => x.LastPlayed)
            .Take(count)
            .ToListAsync(cancellationToken);

        var ids = counts.Select(c => c.TrackId).ToList();
        var tracks = await db.Tracks
            .AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, cancellationToken);

        return counts
            .Where(c => tracks.ContainsKey(c.TrackId))
            .Select(c => new TrackPlayCount(tracks[c.TrackId].ToModel(), c.Plays))
            .ToList();
    }

    public async Task<IReadOnlyList<Track>> GetRecentlyPlayedAsync(int count, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // Last play time per track, newest first: a track played twice appears once.
        var trackIds = await db.History
            .GroupBy(h => h.TrackId)
            .Select(g => new { TrackId = g.Key, LastPlayed = g.Max(h => h.PlayedAtUtc) })
            .OrderByDescending(x => x.LastPlayed)
            .Take(count)
            .Select(x => x.TrackId)
            .ToListAsync(cancellationToken);

        var tracks = await db.Tracks
            .AsNoTracking()
            .Where(t => trackIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, cancellationToken);

        // The SQL "IN" query loses the order, so it is restored from trackIds.
        return trackIds
            .Where(tracks.ContainsKey)
            .Select(id => tracks[id].ToModel())
            .ToList();
    }

    private static Task UpsertTrackAsync(LibraryDbContext db, Track track, CancellationToken cancellationToken) =>
        TrackStore.UpsertAsync(db, [track], cancellationToken);
}
