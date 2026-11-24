namespace YtMusicPlayer.Core.Models;

/// <summary>A track and how many times it was played in some period.</summary>
public sealed record TrackPlayCount(Track Track, int PlayCount);
