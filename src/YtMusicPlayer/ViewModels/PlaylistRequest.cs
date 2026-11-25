using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.ViewModels;

/// <summary>
/// What the playlist page should show: a title, a cover and a way to get the tracks.
/// One shape for every kind of list (YouTube playlists, generated mixes, genre charts), so the
/// page does not need to know where the tracks come from.
/// </summary>
/// <param name="Title">Heading of the page.</param>
/// <param name="ThumbnailUrl">Cover; if null, the first track's cover is used.</param>
/// <param name="LoadTracks">Returns the tracks (already known or loaded from the network).</param>
/// <param name="OwnPlaylistId">Id of an own playlist (editable), or null for mixes, charts and YouTube lists.</param>
public sealed record PlaylistRequest(
    string Title,
    string? ThumbnailUrl,
    Func<CancellationToken, Task<IReadOnlyList<Track>>> LoadTracks,
    string? OwnPlaylistId = null)
{
    /// <summary>For lists whose tracks are already in memory (generated mixes).</summary>
    public static PlaylistRequest FromPlaylist(Playlist playlist)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        return new PlaylistRequest(playlist.Title, playlist.ThumbnailUrl, _ => Task.FromResult(playlist.Tracks));
    }
}
