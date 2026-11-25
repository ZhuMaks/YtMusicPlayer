using Microsoft.EntityFrameworkCore;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Data.Entities;

namespace YtMusicPlayer.Data;

/// <summary><see cref="ISettingsRepository"/> in the local SQLite database.</summary>
public sealed class SqliteSettingsRepository(IDbContextFactory<LibraryDbContext> contextFactory, TimeProvider time, LibraryChangeNotifier changes)
    : ISettingsRepository
{
    public async Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.Settings.AsNoTracking().Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var row = await db.Settings.FindAsync([key], cancellationToken);

        // Same value: keep the old time, otherwise this device would "win" with a change nobody made.
        if (row?.Value == value)
        {
            return;
        }

        var now = time.GetUtcNow().UtcDateTime;
        if (row is null)
        {
            db.Settings.Add(new SettingEntity { Key = key, Value = value, UpdatedAtUtc = now });
        }
        else
        {
            row.Value = value;
            row.UpdatedAtUtc = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        changes.NotifyChanged();
    }

    public async Task SetIfMissingAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        if (await db.Settings.AnyAsync(s => s.Key == key, cancellationToken))
        {
            return;
        }

        db.Settings.Add(new SettingEntity { Key = key, Value = value, UpdatedAtUtc = DateTime.UnixEpoch });
        await db.SaveChangesAsync(cancellationToken);
        changes.NotifyChanged();
    }
}
