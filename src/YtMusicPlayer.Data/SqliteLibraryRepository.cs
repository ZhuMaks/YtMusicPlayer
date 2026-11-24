using Microsoft.EntityFrameworkCore;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Data.Entities;

namespace YtMusicPlayer.Data;

/// <summary><see cref="ILibraryRepository"/> stored in a local SQLite database.</summary>
/// <remarks>
/// A short-lived DbContext is created per operation from a factory: DbContext is not
/// thread-safe, and in a desktop/mobile app there is no request scope to own it.
/// </remarks>
public sealed class SqliteLibraryRepository(IDbContextFactory<LibraryDbContext> contextFactory) : ILibraryRepository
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

        if (isLiked && existing is null)
        {
            await UpsertTrackAsync(db, track, cancellationToken);
            db.LikedTracks.Add(new LikedTrackEntity { TrackId = track.Id, LikedAtUtc = DateTime.UtcNow });
        }
        else if (!isLiked && existing is not null)
        {
            db.LikedTracks.Remove(existing);
        }

        await db.SaveChangesAsync(cancellationToken);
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

    public async Task<int> ImportHistoryAsync(IReadOnlyList<PlayRecord> plays, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plays);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // A new import replaces the previous one.
        await DeleteImportedAsync(db, cancellationToken);

        // Load what is already there once, then compare in memory: one query instead of one per play.
        var knownTracks = (await db.Tracks.Select(t => t.Id).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        var knownPlays = (await db.History
                .Select(h => new { h.TrackId, h.PlayedAtUtc })
                .ToListAsync(cancellationToken))
            .Select(h => (h.TrackId, h.PlayedAtUtc))
            .ToHashSet();

        var added = 0;
        foreach (var play in plays)
        {
            var playedAtUtc = play.PlayedAt.UtcDateTime;
            if (!knownPlays.Add((play.Track.Id, playedAtUtc)))
            {
                continue;
            }

            // Existing tracks keep their (usually better) details, e.g. the real duration.
            if (knownTracks.Add(play.Track.Id))
            {
                db.Tracks.Add(TrackEntity.FromModel(play.Track));
            }

            db.History.Add(new HistoryEntryEntity { TrackId = play.Track.Id, PlayedAtUtc = playedAtUtc, Source = PlaySource.Imported });
            added++;
        }

        // One transaction for the whole import: thousands of rows are written in a second, not minutes.
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return added;
    }

    public async Task ClearImportedHistoryAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await DeleteImportedAsync(db, cancellationToken);
    }

    public async Task<int> GetImportedPlayCountAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.History.CountAsync(h => h.Source == PlaySource.Imported, cancellationToken);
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
            .Where(h => h.Source == PlaySource.App)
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

    // ExecuteDeleteAsync runs one SQL DELETE in the database, without loading the rows first.
    private static async Task DeleteImportedAsync(LibraryDbContext db, CancellationToken cancellationToken)
    {
        await db.History.Where(h => h.Source == PlaySource.Imported).ExecuteDeleteAsync(cancellationToken);

        // Tracks that are no longer referenced by anything are removed too.
        await db.Tracks
            .Where(t => !db.History.Any(h => h.TrackId == t.Id) && !db.LikedTracks.Any(l => l.TrackId == t.Id))
            .ExecuteDeleteAsync(cancellationToken);
    }

    private static async Task UpsertTrackAsync(LibraryDbContext db, Track track, CancellationToken cancellationToken)
    {
        var entity = await db.Tracks.FindAsync([track.Id], cancellationToken);
        if (entity is null)
        {
            db.Tracks.Add(TrackEntity.FromModel(track));
        }
        else
        {
            entity.UpdateFrom(track);
        }
    }
}
