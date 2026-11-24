using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>
/// The user's local music library: liked tracks and listening history.
/// </summary>
/// <remarks>
/// Repository pattern: Core describes what is stored, the Data project decides how (SQLite).
/// </remarks>
public interface ILibraryRepository
{
    /// <summary>Whether the track is in "Liked tracks".</summary>
    Task<bool> IsLikedAsync(string trackId, CancellationToken cancellationToken = default);

    /// <summary>Adds the track to, or removes it from, "Liked tracks".</summary>
    Task SetLikedAsync(Track track, bool isLiked, CancellationToken cancellationToken = default);

    /// <summary>Liked tracks, most recently liked first.</summary>
    Task<IReadOnlyList<Track>> GetLikedTracksAsync(CancellationToken cancellationToken = default);

    /// <summary>Records that the track was played.</summary>
    Task AddToHistoryAsync(Track track, DateTimeOffset playedAt, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds plays from an external history (e.g. Google Takeout). Plays already present
    /// (same track, same time) are skipped, and existing track details are not overwritten.
    /// </summary>
    /// <returns>Number of plays added.</returns>
    Task<int> ImportHistoryAsync(IReadOnlyList<PlayRecord> plays, CancellationToken cancellationToken = default);

    /// <summary>Tracks played since <paramref name="since"/>, most played first.</summary>
    Task<IReadOnlyList<TrackPlayCount>> GetMostPlayedAsync(DateTimeOffset since, int count, CancellationToken cancellationToken = default);

    /// <summary>Distinct recently played tracks, most recent first.</summary>
    Task<IReadOnlyList<Track>> GetRecentlyPlayedAsync(int count, CancellationToken cancellationToken = default);
}
