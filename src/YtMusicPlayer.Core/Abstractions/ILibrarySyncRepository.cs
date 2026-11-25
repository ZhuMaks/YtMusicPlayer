using YtMusicPlayer.Core.Sync;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>The local side of library sync: reads the synced data and merges data from other devices.</summary>
public interface ILibrarySyncRepository
{
    /// <summary>Everything that is synced, sorted (see <see cref="LibrarySnapshot"/>).</summary>
    Task<LibrarySnapshot> ExportAsync(CancellationToken cancellationToken = default);

    /// <summary>Merges a snapshot from the cloud into the local library (see <see cref="LibrarySnapshotMerger"/>).</summary>
    /// <returns>True if the local library changed.</returns>
    Task<bool> MergeAsync(LibrarySnapshot remote, CancellationToken cancellationToken = default);
}
