using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>Popular tracks ("charts", "trending") for a genre or region.</summary>
public interface IChartService
{
    /// <summary>Returns the current top tracks matching <paramref name="query"/> (e.g. "rock").</summary>
    Task<IReadOnlyList<Track>> GetTopTracksAsync(string query, int maxTracks, CancellationToken cancellationToken = default);
}
