using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Tests.Fakes;

/// <summary>Returns prepared "similar tracks" per seed id; counts requests.</summary>
internal sealed class FakeRadio : IRadioService
{
    public Dictionary<string, List<Track>> Stations { get; } = [];

    public HashSet<string> FailingSeeds { get; } = [];

    public List<string> Requests { get; } = [];

    public Task<IReadOnlyList<Track>> GetRadioAsync(Track seed, int maxTracks, CancellationToken cancellationToken = default)
    {
        lock (Requests)
        {
            Requests.Add(seed.Id);
        }

        if (FailingSeeds.Contains(seed.Id))
        {
            throw new HttpRequestException("network down");
        }

        IReadOnlyList<Track> tracks = Stations.TryGetValue(seed.Id, out var list) ? list.Take(maxTracks).ToList() : [];
        return Task.FromResult(tracks);
    }
}
