using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>Searches for music tracks by title, artist or keywords.</summary>
public interface ITrackSearchService
{
    /// <summary>Returns music tracks matching <paramref name="query"/>.</summary>
    /// <param name="query">Free-text search query.</param>
    /// <param name="cancellationToken">Token to cancel the request.</param>
    Task<IReadOnlyList<Track>> SearchAsync(string query, CancellationToken cancellationToken = default);
}
