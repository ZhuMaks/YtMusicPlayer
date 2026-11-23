namespace YtMusicPlayer.Core.Models;

/// <summary>An ordered collection of tracks.</summary>
/// <param name="Id">Unique id (YouTube playlist id or a local id).</param>
/// <param name="Title">Playlist title.</param>
/// <param name="Tracks">Tracks in playback order.</param>
/// <param name="Source">Where the playlist comes from.</param>
/// <param name="ThumbnailUrl">Cover image URL, if known.</param>
public sealed record Playlist(
    string Id,
    string Title,
    IReadOnlyList<Track> Tracks,
    PlaylistSource Source = PlaylistSource.Local,
    string? ThumbnailUrl = null);
