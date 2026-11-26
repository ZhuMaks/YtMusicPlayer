using YtMusicPlayer.Core.Downloads;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>Saves a track's audio (and cover) into a folder.</summary>
public interface ITrackDownloader
{
    /// <param name="track">The track to save.</param>
    /// <param name="folder">Folder for the files (exists).</param>
    /// <param name="progress">Receives 0..1; may be called on any thread.</param>
    /// <param name="cancellationToken">Cancels the download; a partial file is removed.</param>
    Task<DownloadResult> DownloadAsync(Track track, string folder, IProgress<double>? progress, CancellationToken cancellationToken = default);
}
