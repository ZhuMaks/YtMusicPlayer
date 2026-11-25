using YtMusicPlayer.Core.Sync;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>The local side of library sync: reads the synced data and merges data from other devices.</summary>
public interface ILibrarySyncRepository
{
    /// <summary>Likes, playlists and deletions, sorted (see <see cref="LibrarySnapshot"/>).</summary>
    Task<LibrarySnapshot> ExportAsync(CancellationToken cancellationToken = default);

    /// <summary>Merges a snapshot from the cloud into the local library (see <see cref="LibrarySnapshotMerger"/>).</summary>
    /// <returns>True if the local library changed.</returns>
    Task<bool> MergeAsync(LibrarySnapshot remote, CancellationToken cancellationToken = default);

    /// <summary>Number of local plays per month ("yyyy-MM"); a cheap way to see which months changed.</summary>
    Task<IReadOnlyDictionary<string, int>> GetHistoryMonthCountsAsync(CancellationToken cancellationToken = default);

    /// <summary>All local plays of a month, newest first.</summary>
    Task<HistoryMonthSnapshot> ExportHistoryMonthAsync(string month, CancellationToken cancellationToken = default);

    /// <summary>Adds the plays of a cloud month file that are missing locally.</summary>
    /// <returns>How many plays were added.</returns>
    Task<int> MergeHistoryMonthAsync(HistoryMonthSnapshot remote, CancellationToken cancellationToken = default);

    /// <summary>What this device knew about each cloud file after its last sync with <paramref name="accountId"/>.</summary>
    Task<IReadOnlyDictionary<string, SyncFileState>> GetFileStatesAsync(string accountId, CancellationToken cancellationToken = default);

    /// <summary>Remembers the state of a cloud file after a sync.</summary>
    Task SaveFileStateAsync(string accountId, SyncFileState state, CancellationToken cancellationToken = default);
}
