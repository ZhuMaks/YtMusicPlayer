using YtMusicPlayer.Core.Downloads;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>Remembers which tracks are on the device (this device only: downloads are not synced).</summary>
public interface IDownloadRepository
{
    Task<IReadOnlyList<DownloadedTrack>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Adds or replaces the download of a track.</summary>
    Task AddAsync(DownloadedTrack download, CancellationToken cancellationToken = default);

    Task RemoveAsync(string trackId, CancellationToken cancellationToken = default);

    Task RemoveAllAsync(CancellationToken cancellationToken = default);
}
