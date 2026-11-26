using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>
/// Reading the whole listening history (for the History page and play counts).
/// </summary>
/// <remarks>
/// Kept apart from <see cref="ILibraryRepository"/> on purpose (interface segregation): the
/// recommendations need a few simple queries, the History page needs paging, search and totals,
/// and neither should depend on what the other uses.
/// </remarks>
public interface IHistoryRepository
{
    /// <summary>Individual plays, newest (or oldest) first, one page at a time.</summary>
    Task<IReadOnlyList<PlayRecord>> GetPlaysAsync(HistoryQuery query, CancellationToken cancellationToken = default);

    /// <summary>Every track played in the period with how often, most played first.</summary>
    Task<IReadOnlyList<TrackPlayCount>> GetTrackCountsAsync(HistoryQuery query, CancellationToken cancellationToken = default);

    Task<HistoryStats> GetStatsAsync(DateTimeOffset since, CancellationToken cancellationToken = default);

    /// <summary>How many times the track was played, ever (on all synced devices).</summary>
    Task<int> GetPlayCountAsync(string trackId, CancellationToken cancellationToken = default);
}
