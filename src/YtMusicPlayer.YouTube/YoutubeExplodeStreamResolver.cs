using YoutubeExplode;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube;

/// <summary>
/// Resolves the best audio-only stream of a YouTube video (usually Opus ~160 kbps).
/// One concrete strategy for <see cref="IAudioStreamResolver"/>.
/// </summary>
public sealed class YoutubeExplodeStreamResolver(YoutubeClientProvider clients) : IAudioStreamResolver
{
    // YouTube stream URLs stay valid for about six hours.
    private static readonly TimeSpan s_urlLifetime = TimeSpan.FromHours(5);

    public async Task<AudioStreamInfo> ResolveAsync(string trackId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);

        var manifest = await clients.RunAsync(
            client => client.Videos.Streams.GetManifestAsync(trackId, cancellationToken).AsTask(),
            cancellationToken);

        var best = manifest.GetAudioOnlyStreams()
            .OrderByDescending(s => s.Bitrate.BitsPerSecond)
            .FirstOrDefault()
            ?? throw new InvalidOperationException($"Video '{trackId}' has no audio-only streams.");

        return new AudioStreamInfo(
            new Uri(best.Url),
            best.Container.Name,
            best.AudioCodec,
            (int)Math.Round(best.Bitrate.KiloBitsPerSecond),
            DateTimeOffset.UtcNow + s_urlLifetime);
    }
}
