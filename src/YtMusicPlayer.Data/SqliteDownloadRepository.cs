using Microsoft.EntityFrameworkCore;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Downloads;
using YtMusicPlayer.Data.Entities;

namespace YtMusicPlayer.Data;

/// <summary><see cref="IDownloadRepository"/> in the local SQLite database.</summary>
/// <remarks>Downloads belong to this device, so unlike the library they do not notify the sync.</remarks>
public sealed class SqliteDownloadRepository(IDbContextFactory<LibraryDbContext> contextFactory) : IDownloadRepository
{
    public async Task<IReadOnlyList<DownloadedTrack>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.Downloads.AsNoTracking().OrderByDescending(d => d.DownloadedAtUtc).ToListAsync(cancellationToken);
        return rows.Select(r => r.ToModel()).ToList();
    }

    public async Task AddAsync(DownloadedTrack download, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(download);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await db.Downloads.FindAsync([download.Track.Id], cancellationToken);
        if (existing is not null)
        {
            db.Downloads.Remove(existing);
        }

        db.Downloads.Add(DownloadEntity.FromModel(download));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(string trackId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (await db.Downloads.FindAsync([trackId], cancellationToken) is { } row)
        {
            db.Downloads.Remove(row);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task RemoveAllAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        db.Downloads.RemoveRange(await db.Downloads.ToListAsync(cancellationToken));
        await db.SaveChangesAsync(cancellationToken);
    }
}
