namespace YtMusicPlayer.Core.Abstractions;

/// <summary>The latest search queries, kept in the library so they sync between devices.</summary>
public interface ISearchHistoryRepository
{
    /// <summary>Newest first, at most <see cref="Search.RecentSearches.MaxCount"/>.</summary>
    Task<IReadOnlyList<string>> GetRecentAsync(CancellationToken cancellationToken = default);

    /// <summary>Puts the query on top (a repeated query moves up instead of appearing twice).</summary>
    Task AddAsync(string query, CancellationToken cancellationToken = default);

    /// <summary>Forgets one query (on all devices).</summary>
    Task RemoveAsync(string query, CancellationToken cancellationToken = default);

    /// <summary>Forgets all queries (on all devices).</summary>
    Task ClearAsync(CancellationToken cancellationToken = default);
}
