using Microsoft.EntityFrameworkCore;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Search;
using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.Data.Entities;

namespace YtMusicPlayer.Data;

/// <summary><see cref="ISearchHistoryRepository"/> in the local SQLite database.</summary>
public sealed class SqliteSearchHistoryRepository(IDbContextFactory<LibraryDbContext> contextFactory, TimeProvider time, LibraryChangeNotifier changes)
    : ISearchHistoryRepository
{
    public async Task<IReadOnlyList<string>> GetRecentAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.SearchHistory
            .AsNoTracking()
            .OrderByDescending(s => s.SearchedAtUtc)
            .Take(RecentSearches.MaxCount)
            .Select(s => s.Query)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(string query, CancellationToken cancellationToken = default)
    {
        if (RecentSearches.Normalize(query) is not { } clean)
        {
            return;
        }

        var key = RecentSearches.Key(clean);
        var now = time.GetUtcNow().UtcDateTime;

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.SearchHistory.ToListAsync(cancellationToken);
        var row = rows.Find(r => r.Key == key);
        if (row is null)
        {
            row = new SearchHistoryEntity { Key = key, Query = clean, SearchedAtUtc = now };
            db.SearchHistory.Add(row);
            rows.Add(row);
        }
        else
        {
            row.Query = clean;
            row.SearchedAtUtc = now;
        }

        // Only the newest queries are kept; older ones simply fall off (no tombstone: nobody removed them).
        foreach (var old in rows.OrderByDescending(r => r.SearchedAtUtc).Skip(RecentSearches.MaxCount))
        {
            db.SearchHistory.Remove(old);
        }

        await Tombstones.ClearAsync(db, SyncItemKind.SearchQuery, key, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        changes.NotifyChanged();
    }

    public async Task RemoveAsync(string query, CancellationToken cancellationToken = default)
    {
        if (RecentSearches.Normalize(query) is not { } clean)
        {
            return;
        }

        var key = RecentSearches.Key(clean);
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var row = await db.SearchHistory.FindAsync([key], cancellationToken);
        if (row is null)
        {
            return;
        }

        db.SearchHistory.Remove(row);
        await Tombstones.MarkDeletedAsync(db, SyncItemKind.SearchQuery, key, time.GetUtcNow().UtcDateTime, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        changes.NotifyChanged();
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.SearchHistory.ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return;
        }

        var now = time.GetUtcNow().UtcDateTime;
        foreach (var row in rows)
        {
            await Tombstones.MarkDeletedAsync(db, SyncItemKind.SearchQuery, row.Key, now, cancellationToken);
        }

        db.SearchHistory.RemoveRange(rows);
        await db.SaveChangesAsync(cancellationToken);
        changes.NotifyChanged();
    }
}
