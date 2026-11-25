using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Sync;

/// <summary>Kind of library item a <see cref="SyncTombstone"/> refers to.</summary>
public enum SyncItemKind
{
    Like = 0,
    Playlist = 1,

    /// <summary>A removed search query (the id is <see cref="Search.RecentSearches.Key"/>).</summary>
    SearchQuery = 2,
}

/// <summary>A liked track. <paramref name="LikedAtUtc"/> is also the version of the like.</summary>
public sealed record SyncedLike(string TrackId, DateTime LikedAtUtc);

/// <summary>An own playlist; <paramref name="UpdatedAtUtc"/> changes with every edit and is its version.</summary>
public sealed record SyncedPlaylist(string Id, string Name, DateTime CreatedAtUtc, DateTime UpdatedAtUtc, IReadOnlyList<string> TrackIds);

/// <summary>A query from the search history; the time is also its version.</summary>
public sealed record SyncedSearch(string Query, DateTime SearchedAtUtc);

/// <summary>An app setting that follows the user to every device (e.g. autoplay).</summary>
public sealed record SyncedSetting(string Key, string Value, DateTime UpdatedAtUtc);

/// <summary>What a device was playing (see <see cref="Models.PlaybackSession"/>); one per device.</summary>
public sealed record SyncedSession(string DeviceId, string DeviceName, IReadOnlyList<string> TrackIds, TimeSpan Position, DateTime UpdatedAtUtc);

/// <summary>One play from the listening history.</summary>
public sealed record SyncedPlay(string TrackId, DateTime PlayedAtUtc);

/// <summary>
/// "This item was deleted at this time" (a tombstone). Without it a deleted item would look like
/// a new one that the other device simply hasn't seen yet, and the next sync would bring it back.
/// </summary>
public sealed record SyncTombstone(SyncItemKind Kind, string Id, DateTime DeletedAtUtc);

/// <summary>
/// The main sync file: likes, own playlists, search history, settings and deletions, plus the metadata of the tracks they
/// reference. The listening history is kept in separate monthly files (<see cref="HistoryMonthSnapshot"/>).
/// </summary>
/// <remarks>
/// Lists are kept sorted (see <see cref="LibrarySnapshotMerger"/>), so two snapshots with the same
/// content serialize to the same text and the app can tell "nothing changed" by comparing them.
/// </remarks>
public sealed record LibrarySnapshot
{
    /// <summary>Version of the file format; an app never overwrites a file from a newer version.</summary>
    /// <remarks>2: history moved to monthly files. Version 1 files still contain it and are merged as before.</remarks>
    public const int CurrentFormatVersion = 2;

    public int FormatVersion { get; init; } = CurrentFormatVersion;

    public IReadOnlyList<Track> Tracks { get; init; } = [];

    public IReadOnlyList<SyncedLike> Likes { get; init; } = [];

    public IReadOnlyList<SyncedPlaylist> Playlists { get; init; } = [];

    /// <summary>Only in version 1 files; newer files keep plays in <see cref="HistoryMonthSnapshot"/>.</summary>
    public IReadOnlyList<SyncedPlay> History { get; init; } = [];

    public IReadOnlyList<SyncTombstone> Tombstones { get; init; } = [];

    /// <summary>The latest search queries, newest first.</summary>
    public IReadOnlyList<SyncedSearch> SearchHistory { get; init; } = [];

    /// <summary>Synced settings, by key.</summary>
    public IReadOnlyList<SyncedSetting> Settings { get; init; } = [];

    /// <summary>The playback session of every device, by device id.</summary>
    public IReadOnlyList<SyncedSession> Sessions { get; init; } = [];

    public static LibrarySnapshot Empty { get; } = new();
}
