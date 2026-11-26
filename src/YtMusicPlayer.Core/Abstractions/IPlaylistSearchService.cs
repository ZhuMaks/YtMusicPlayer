using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>Finds public playlists that other people made, and reads their tracks.</summary>
public interface IPlaylistSearchService
{
    /// <summary>Playlists matching <paramref name="query"/>, best matches first (without tracks).</summary>
    Task<IReadOnlyList<PlaylistInfo>> SearchPlaylistsAsync(string query, int maxResults, CancellationToken cancellationToken = default);

    /// <summary>The playable tracks of a public playlist, in playlist order.</summary>
    Task<IReadOnlyList<Track>> GetTracksAsync(string playlistId, CancellationToken cancellationToken = default);
}
