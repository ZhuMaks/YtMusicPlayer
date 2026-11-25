using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Sync;

/// <summary>Kind of library item a <see cref="SyncTombstone"/> refers to.</summary>
public enum SyncItemKind
{
    Like = 0,
    Playlist = 1,
}

/// <summary>A liked track. <paramref name="LikedAtUtc"/> is also the version of the like.</summary>
public sealed record SyncedLike(string TrackId, DateTime LikedAtUtc);

/// <summary>An own playlist; <paramref name="UpdatedAtUtc"/> changes with every edit and is its version.</summary>
public sealed record SyncedPlaylist(string Id, string Name, DateTime CreatedAtUtc, DateTime UpdatedAtUtc, IReadOnlyList<string> TrackIds);

/// <summary>One play from the listening history.</summary>
public sealed record SyncedPlay(string TrackId, DateTime PlayedAtUtc);

/// <summary>
/// "This item was deleted at this time" (a tombstone). Without it a deleted item would look like
/// a new one that the other device simply hasn't seen yet, and the next sync would bring it back.
/// </summary>
public sealed record SyncTombstone(SyncItemKind Kind, string Id, DateTime DeletedAtUtc);

/// <summary>
/// Everything that is synced between devices: likes, own playlists, recent history and deletions,
/// plus the metadata of the tracks they reference. Stored as one file in the cloud.
/// </summary>
/// <remarks>
/// Lists are kept sorted (see <see cref="LibrarySnapshotMerger"/>), so two snapshots with the same
/// content serialize to the same text and the app can tell "nothing changed" by comparing them.
/// </remarks>
public sealed record LibrarySnapshot
{
    /// <summary>Version of the file format; an app never overwrites a file from a newer version.</summary>
    public const int CurrentFormatVersion = 1;

    public int FormatVersion { get; init; } = CurrentFormatVersion;

    public IReadOnlyList<Track> Tracks { get; init; } = [];

    public IReadOnlyList<SyncedLike> Likes { get; init; } = [];

    public IReadOnlyList<SyncedPlaylist> Playlists { get; init; } = [];

    public IReadOnlyList<SyncedPlay> History { get; init; } = [];

    public IReadOnlyList<SyncTombstone> Tombstones { get; init; } = [];

    public static LibrarySnapshot Empty { get; } = new();
}
