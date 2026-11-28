namespace YtMusicPlayer.Core.Abstractions;

/// <summary>
/// View counts of the videos a search finds, read from the search results page in one request
/// (cheaper than asking for every video on its own).
/// </summary>
public interface ISearchViewCounts
{
    /// <summary>Video id to view count; empty when YouTube does not say (the caller then asks per video).</summary>
    Task<IReadOnlyDictionary<string, long>> GetAsync(string query, CancellationToken cancellationToken = default);
}
