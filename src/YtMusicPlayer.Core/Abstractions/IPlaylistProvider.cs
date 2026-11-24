using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>Provides the current user's playlists from an external source (e.g. YouTube).</summary>
public interface IPlaylistProvider
{
    /// <summary>Returns the playlists of the signed-in user (without tracks).</summary>
    /// <param name="cancellationToken">Token to cancel the request.</param>
    Task<IReadOnlyList<PlaylistInfo>> GetPlaylistsAsync(CancellationToken cancellationToken = default);

    /// <summary>Returns the playable tracks of a playlist, in playlist order.</summary>
    /// <param name="playlistId">Id from <see cref="PlaylistInfo.Id"/>.</param>
    /// <param name="cancellationToken">Token to cancel the request.</param>
    Task<IReadOnlyList<Track>> GetTracksAsync(string playlistId, CancellationToken cancellationToken = default);
}
