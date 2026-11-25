namespace YtMusicPlayer.Core.Abstractions;

/// <summary>A file in the cloud folder and its version (a number that grows with every change).</summary>
public sealed record RemoteFileInfo(string Name, long Version);

/// <summary>The cloud side of library sync: a folder of files in the user's account.</summary>
public interface IRemoteLibraryStore
{
    /// <summary>All files with their current versions (one request, so unchanged files can be skipped).</summary>
    Task<IReadOnlyList<RemoteFileInfo>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>The file's content, or null if it does not exist.</summary>
    Task<byte[]?> DownloadAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>Creates or replaces the file.</summary>
    /// <returns>The file's new version.</returns>
    Task<long> UploadAsync(string name, byte[] content, CancellationToken cancellationToken = default);
}
