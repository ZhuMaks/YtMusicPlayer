using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.Data.Entities;

namespace YtMusicPlayer.Data;

/// <summary>Writes and removes deletion markers (see <see cref="SyncTombstoneEntity"/>).</summary>
internal static class Tombstones
{
    public static async Task MarkDeletedAsync(LibraryDbContext db, SyncItemKind kind, string itemId, DateTime deletedAtUtc, CancellationToken cancellationToken)
    {
        var existing = await db.SyncTombstones.FindAsync([kind, itemId], cancellationToken);
        if (existing is null)
        {
            db.SyncTombstones.Add(new SyncTombstoneEntity { Kind = kind, ItemId = itemId, DeletedAtUtc = deletedAtUtc });
        }
        else
        {
            existing.DeletedAtUtc = deletedAtUtc;
        }
    }

    public static async Task ClearAsync(LibraryDbContext db, SyncItemKind kind, string itemId, CancellationToken cancellationToken)
    {
        var existing = await db.SyncTombstones.FindAsync([kind, itemId], cancellationToken);
        if (existing is not null)
        {
            db.SyncTombstones.Remove(existing);
        }
    }
}
