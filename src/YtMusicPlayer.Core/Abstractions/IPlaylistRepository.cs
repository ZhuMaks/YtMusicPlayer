using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>The user's own playlists, stored on the device.</summary>
public interface IPlaylistRepository
{
    /// <summary>All own playlists, most recently changed first (without tracks).</summary>
    Task<IReadOnlyList<PlaylistInfo>> GetPlaylistsAsync(CancellationToken cancellationToken = default);

    /// <summary>A playlist with its tracks in order, or null if it does not exist.</summary>
    Task<Playlist?> GetAsync(string playlistId, CancellationToken cancellationToken = default);

    /// <summary>Creates a playlist (optionally pre-filled, e.g. a saved mix) and returns its id.</summary>
    Task<string> CreateAsync(string name, IEnumerable<Track> tracks, CancellationToken cancellationToken = default);

    /// <summary>Renames a playlist.</summary>
    Task RenameAsync(string playlistId, string name, CancellationToken cancellationToken = default);

    /// <summary>Deletes a playlist (the tracks stay in the library).</summary>
    Task DeleteAsync(string playlistId, CancellationToken cancellationToken = default);

    /// <summary>Appends tracks; tracks already in the playlist are skipped.</summary>
    /// <returns>How many tracks were added.</returns>
    Task<int> AddTracksAsync(string playlistId, IEnumerable<Track> tracks, CancellationToken cancellationToken = default);

    /// <summary>Removes a track from a playlist.</summary>
    Task RemoveTrackAsync(string playlistId, string trackId, CancellationToken cancellationToken = default);

    /// <summary>Stores a new order: <paramref name="orderedTrackIds"/> lists every track of the playlist.</summary>
    Task ReorderAsync(string playlistId, IReadOnlyList<string> orderedTrackIds, CancellationToken cancellationToken = default);
}
