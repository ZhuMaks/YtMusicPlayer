using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>Provides the current user's playlists from an external source (e.g. YouTube).</summary>
public interface IPlaylistProvider
{
    /// <summary>Returns all playlists of the signed-in user, including their tracks.</summary>
    /// <param name="cancellationToken">Token to cancel the request.</param>
    Task<IReadOnlyList<Playlist>> GetPlaylistsAsync(CancellationToken cancellationToken = default);
}
