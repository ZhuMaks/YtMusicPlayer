using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Tests.Fakes;

/// <summary>In-memory library: tests fill the lists directly.</summary>
internal sealed class FakeLibrary : ILibraryRepository
{
    public List<Track> Liked { get; } = [];

    public List<(Track Track, DateTimeOffset PlayedAt)> History { get; } = [];

    public Task<bool> IsLikedAsync(string trackId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Liked.Exists(t => t.Id == trackId));

    public Task SetLikedAsync(Track track, bool isLiked, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<IReadOnlyList<Track>> GetLikedTracksAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Track>>(Liked);

    public Task AddToHistoryAsync(Track track, DateTimeOffset playedAt, CancellationToken cancellationToken = default)
    {
        History.Add((track, playedAt));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PlayRecord>> GetPlaysAsync(DateTimeOffset since, int max, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PlayRecord>>(History
            .Where(h => h.PlayedAt >= since)
            .OrderByDescending(h => h.PlayedAt)
            .Take(max)
            .Select(h => new PlayRecord(h.Track, h.PlayedAt))
            .ToList());

    public Task<IReadOnlyList<TrackPlayCount>> GetMostPlayedAsync(DateTimeOffset since, int count, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TrackPlayCount>>(History
            .Where(h => h.PlayedAt >= since)
            .GroupBy(h => h.Track.Id)
            .Select(g => new TrackPlayCount(g.First().Track, g.Count()))
            .OrderByDescending(p => p.PlayCount)
            .Take(count)
            .ToList());

    public Task<IReadOnlyList<Track>> GetRecentlyPlayedAsync(int count, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Track>>(History.OrderByDescending(h => h.PlayedAt).Select(h => h.Track).Distinct().Take(count).ToList());

    /// <summary>Adds <paramref name="times"/> plays of the track at <paramref name="at"/>.</summary>
    public void Play(Track track, int times, DateTimeOffset at)
    {
        for (var i = 0; i < times; i++)
        {
            History.Add((track, at));
        }
    }
}
