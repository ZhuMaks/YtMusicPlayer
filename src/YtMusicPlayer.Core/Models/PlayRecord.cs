namespace YtMusicPlayer.Core.Models;

/// <summary>One play of a track at a moment in time.</summary>
public sealed record PlayRecord(Track Track, DateTimeOffset PlayedAt);
