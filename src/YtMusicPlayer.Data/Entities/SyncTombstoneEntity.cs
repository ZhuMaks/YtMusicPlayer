using YtMusicPlayer.Core.Sync;

namespace YtMusicPlayer.Data.Entities;

/// <summary>Remembers that an item was deleted, so sync can delete it on the other devices too.</summary>
public sealed class SyncTombstoneEntity
{
    public SyncItemKind Kind { get; set; }

    /// <summary>Track id for a like, playlist id for a playlist.</summary>
    public required string ItemId { get; set; }

    public DateTime DeletedAtUtc { get; set; }
}
