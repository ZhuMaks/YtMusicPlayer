using YtMusicPlayer.Core.Lyrics;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>Finds the lyrics of a track.</summary>
public interface ILyricsService
{
    /// <summary>The lyrics (synced when available), or null if none were found.</summary>
    Task<TrackLyrics?> GetLyricsAsync(Track track, CancellationToken cancellationToken = default);
}
