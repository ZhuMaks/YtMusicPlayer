using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Downloads;

/// <summary>Where a track stands with downloading.</summary>
public enum DownloadState
{
    /// <summary>Not on the device.</summary>
    None,

    /// <summary>Waiting for its turn (or for Wi-Fi).</summary>
    Queued,

    Downloading,

    /// <summary>On the device: plays without the internet.</summary>
    Downloaded,

    /// <summary>The last attempt failed; downloading it again retries.</summary>
    Failed,
}

/// <summary>A track kept on the device.</summary>
/// <param name="Track">The track; its <see cref="Track.ThumbnailUrl"/> is the saved cover file when there is one.</param>
/// <param name="FilePath">The audio file.</param>
/// <param name="SizeBytes">Size of the audio file.</param>
/// <param name="DownloadedAt">When it was downloaded.</param>
/// <param name="IsAutomatic">Kept by the smart cache (may be removed by it), not downloaded by the user.</param>
public sealed record DownloadedTrack(Track Track, string FilePath, long SizeBytes, DateTimeOffset DownloadedAt, bool IsAutomatic = false);

/// <summary>What <see cref="Abstractions.ITrackDownloader"/> saved.</summary>
/// <param name="FilePath">The audio file.</param>
/// <param name="SizeBytes">Its size.</param>
/// <param name="ThumbnailPath">The saved cover, or null if it could not be fetched.</param>
public sealed record DownloadResult(string FilePath, long SizeBytes, string? ThumbnailPath);

/// <summary>A download changed state or progressed.</summary>
/// <param name="TrackId">The track, or null when many changed at once (e.g. everything was deleted).</param>
public sealed class DownloadChangedEventArgs(string? trackId, DownloadState state, double progress) : EventArgs
{
    public string? TrackId { get; } = trackId;

    public DownloadState State { get; } = state;

    /// <summary>0..1 while downloading.</summary>
    public double Progress { get; } = progress;
}
