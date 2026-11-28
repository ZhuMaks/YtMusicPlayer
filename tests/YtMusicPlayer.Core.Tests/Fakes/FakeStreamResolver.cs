using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Tests.Fakes;

/// <summary>Returns a dummy stream, or throws for track ids listed in <see cref="FailingIds"/>.</summary>
internal sealed class FakeStreamResolver : IAudioStreamResolver
{
    public HashSet<string> FailingIds { get; } = [];

    public int CallCount { get; private set; }

    /// <summary>Ids whose lookup waits for <see cref="Gate"/> (a slow network, controlled by the test).</summary>
    public HashSet<string> GatedIds { get; } = [];

    public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<AudioStreamInfo> ResolveAsync(string trackId, CancellationToken cancellationToken = default)
    {
        CallCount++;
        if (FailingIds.Contains(trackId))
        {
            throw new InvalidOperationException($"Stream for '{trackId}' is unavailable.");
        }

        return GatedIds.Contains(trackId)
            ? WaitForGateAsync(trackId)
            : Task.FromResult(CreateStream(trackId));
    }

    private static AudioStreamInfo CreateStream(string trackId) =>
        new(new Uri($"https://example.com/{trackId}"), "webm", "opus", 160);

    private async Task<AudioStreamInfo> WaitForGateAsync(string trackId)
    {
        await Gate.Task;
        return CreateStream(trackId);
    }
}
