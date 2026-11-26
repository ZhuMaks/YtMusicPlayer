using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Downloads;

/// <summary>
/// Plays a downloaded track from its file, everything else from YouTube.
/// </summary>
/// <remarks>
/// A Decorator: it wraps the real resolver and adds one rule in front of it, so neither the player
/// nor the YouTube code had to change to support offline playback.
/// </remarks>
public sealed class OfflineFirstStreamResolver(IAudioStreamResolver online, DownloadManager downloads) : IAudioStreamResolver
{
    public Task<AudioStreamInfo> ResolveAsync(string trackId, CancellationToken cancellationToken = default)
    {
        if (downloads.GetLocalFile(trackId) is { } path)
        {
            var container = Path.GetExtension(path).TrimStart('.');
            return Task.FromResult(new AudioStreamInfo(new Uri(path), container, Codec: string.Empty, BitrateKbps: 0));
        }

        return online.ResolveAsync(trackId, cancellationToken);
    }
}
