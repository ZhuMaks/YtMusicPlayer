using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>
/// Turns a track id into a directly playable audio stream.
/// </summary>
/// <remarks>
/// This is a Strategy: YouTube often changes how streams are delivered, so the
/// concrete implementation (YoutubeExplode, yt-dlp, ...) must be swappable without
/// touching the rest of the app.
/// </remarks>
public interface IAudioStreamResolver
{
    /// <summary>Resolves the best available audio stream for a track.</summary>
    /// <param name="trackId">YouTube video id.</param>
    /// <param name="cancellationToken">Token to cancel the request.</param>
    Task<AudioStreamInfo> ResolveAsync(string trackId, CancellationToken cancellationToken = default);
}
