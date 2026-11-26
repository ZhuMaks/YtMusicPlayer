using System.Globalization;
using Microsoft.EntityFrameworkCore;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Data;

/// <summary><see cref="IHistoryRepository"/> over the History table of the local database.</summary>
public sealed class SqliteHistoryRepository(IDbContextFactory<LibraryDbContext> contextFactory) : IHistoryRepository
{
    public async Task<IReadOnlyList<PlayRecord>> GetPlaysAsync(HistoryQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var plays = db.History.AsNoTracking().Where(h => h.PlayedAtUtc >= query.Since.UtcDateTime);

        if (await MatchingTrackIdsAsync(db, query.Search, cancellationToken) is { } ids)
        {
            plays = plays.Where(h => ids.Contains(h.TrackId));
        }

        // Paging by time: the next page starts after the last play of the previous one.
        if (query.ContinueAfter is { } after)
        {
            var afterUtc = after.UtcDateTime;
            plays = query.OldestFirst ? plays.Where(h => h.PlayedAtUtc > afterUtc) : plays.Where(h => h.PlayedAtUtc < afterUtc);
        }

        plays = query.OldestFirst
            ? plays.OrderBy(h => h.PlayedAtUtc).ThenBy(h => h.Id)
            : plays.OrderByDescending(h => h.PlayedAtUtc).ThenByDescending(h => h.Id);

        var rows = await plays.Take(query.Max).Select(h => new { h.Track, h.PlayedAtUtc }).ToListAsync(cancellationToken);
        return rows.Select(r => new PlayRecord(r.Track.ToModel(), Utc(r.PlayedAtUtc))).ToList();
    }

    public async Task<IReadOnlyList<TrackPlayCount>> GetTrackCountsAsync(HistoryQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var plays = db.History.Where(h => h.PlayedAtUtc >= query.Since.UtcDateTime);
        if (await MatchingTrackIdsAsync(db, query.Search, cancellationToken) is { } ids)
        {
            plays = plays.Where(h => ids.Contains(h.TrackId));
        }

        // Counting runs in SQLite; only one row per track comes back.
        var counts = await plays
            .GroupBy(h => h.TrackId)
            .Select(g => new { TrackId = g.Key, Plays = g.Count(), LastPlayed = g.Max(h => h.PlayedAtUtc) })
            .OrderByDescending(x => x.Plays)
            .ThenByDescending(x => x.LastPlayed)
            .Take(query.Max)
            .ToListAsync(cancellationToken);

        var trackIds = counts.Select(c => c.TrackId).ToList();
        var tracks = await db.Tracks.AsNoTracking().Where(t => trackIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, cancellationToken);
        return counts
            .Where(c => tracks.ContainsKey(c.TrackId))
            .Select(c => new TrackPlayCount(tracks[c.TrackId].ToModel(), c.Plays))
            .ToList();
    }

    public async Task<HistoryStats> GetStatsAsync(DateTimeOffset since, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var sinceUtc = since.UtcDateTime;
        var counts = await db.History
            .Where(h => h.PlayedAtUtc >= sinceUtc)
            .GroupBy(h => h.TrackId)
            .Select(g => new { TrackId = g.Key, Plays = g.Count() })
            .ToListAsync(cancellationToken);

        // Durations are stored as text, so they are added up here rather than in SQL.
        var ids = counts.Select(c => c.TrackId).ToList();
        var durations = await db.Tracks.AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .Select(t => new { t.Id, t.Duration })
            .ToDictionaryAsync(t => t.Id, t => t.Duration, cancellationToken);

        var listened = counts.Aggregate(TimeSpan.Zero, (sum, c) =>
            sum + (durations.TryGetValue(c.TrackId, out var length) ? length * c.Plays : TimeSpan.Zero));
        return new HistoryStats(counts.Sum(c => c.Plays), counts.Count, listened);
    }

    public async Task<int> GetPlayCountAsync(string trackId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.History.CountAsync(h => h.TrackId == trackId, cancellationToken);
    }

    // SQLite compares case-insensitively only for Latin letters, so "кіно" would not find "Кіно".
    // The tracks table is small: it is searched here, and the history is then filtered by id.
    private static async Task<List<string>?> MatchingTrackIdsAsync(LibraryDbContext db, string? search, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return null;
        }

        var text = search.Trim();
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        var tracks = await db.Tracks.AsNoTracking().Select(t => new { t.Id, t.Title, t.Artist }).ToListAsync(cancellationToken);
        return tracks
            .Where(t => compare.IndexOf(t.Title, text, CompareOptions.IgnoreCase) >= 0
                || compare.IndexOf(t.Artist, text, CompareOptions.IgnoreCase) >= 0)
            .Select(t => t.Id)
            .ToList();
    }

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
