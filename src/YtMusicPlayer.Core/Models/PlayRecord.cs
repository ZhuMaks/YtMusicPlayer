namespace YtMusicPlayer.Core.Models;

/// <summary>One play of a track at a moment in time (e.g. an entry of an imported history).</summary>
public sealed record PlayRecord(Track Track, DateTimeOffset PlayedAt);
