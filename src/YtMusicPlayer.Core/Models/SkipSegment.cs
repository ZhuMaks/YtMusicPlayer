namespace YtMusicPlayer.Core.Models;

/// <summary>A part of a track to jump over: from <paramref name="Start"/> to <paramref name="End"/>.</summary>
public sealed record SkipSegment(TimeSpan Start, TimeSpan End);
