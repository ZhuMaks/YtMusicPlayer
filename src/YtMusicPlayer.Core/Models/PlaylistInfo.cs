namespace YtMusicPlayer.Core.Models;

/// <summary>
/// Short description of a playlist without its tracks. Listing playlists this way is cheap;
/// tracks are loaded only when the user opens one.
/// </summary>
/// <param name="Id">Playlist id (YouTube playlist id or a local id).</param>
/// <param name="Title">Playlist title.</param>
/// <param name="TrackCount">Number of tracks, if known.</param>
/// <param name="ThumbnailUrl">Cover image URL, if known.</param>
/// <param name="Source">Where the playlist comes from.</param>
/// <param name="Author">Who made it (channel name), for playlists of other people.</param>
public sealed record PlaylistInfo(
    string Id,
    string Title,
    int? TrackCount,
    string? ThumbnailUrl = null,
    PlaylistSource Source = PlaylistSource.YouTube,
    string? Author = null);
