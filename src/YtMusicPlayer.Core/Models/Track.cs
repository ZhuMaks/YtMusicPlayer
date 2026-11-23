namespace YtMusicPlayer.Core.Models;

/// <summary>
/// A single playable track. In this app every track is backed by a YouTube video,
/// so <see cref="Id"/> is the YouTube video id.
/// </summary>
/// <param name="Id">YouTube video id, e.g. "dQw4w9WgXcQ".</param>
/// <param name="Title">Track title (cleaned from suffixes like "(Official Video)").</param>
/// <param name="Artist">Artist or channel name.</param>
/// <param name="Duration">Track length.</param>
/// <param name="ThumbnailUrl">Cover image URL, if known.</param>
/// <param name="Album">Album name, if known.</param>
public sealed record Track(
    string Id,
    string Title,
    string Artist,
    TimeSpan Duration,
    string? ThumbnailUrl = null,
    string? Album = null);
