namespace YtMusicPlayer.Core.Abstractions;

/// <summary>The cloud side of library sync: one file in the user's account.</summary>
public interface IRemoteLibraryStore
{
    /// <summary>The file's content, or null if no device has synced yet.</summary>
    Task<byte[]?> DownloadAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates or replaces the file.</summary>
    Task UploadAsync(byte[] content, CancellationToken cancellationToken = default);
}
