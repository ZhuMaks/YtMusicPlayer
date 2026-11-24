using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Tests.Fakes;

/// <summary>Returns a dummy stream, or throws for track ids listed in <see cref="FailingIds"/>.</summary>
internal sealed class FakeStreamResolver : IAudioStreamResolver
{
    public HashSet<string> FailingIds { get; } = [];

    public int CallCount { get; private set; }

    public Task<AudioStreamInfo> ResolveAsync(string trackId, CancellationToken cancellationToken = default)
    {
        CallCount++;
        if (FailingIds.Contains(trackId))
        {
            throw new InvalidOperationException($"Stream for '{trackId}' is unavailable.");
        }

        var stream = new AudioStreamInfo(new Uri($"https://example.com/{trackId}"), "webm", "opus", 160);
        return Task.FromResult(stream);
    }
}
