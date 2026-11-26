namespace YtMusicPlayer.Core.Models;

/// <summary>Which plays of the listening history to read.</summary>
/// <param name="Since">Plays at or after this moment (the chosen period).</param>
/// <param name="Search">Only tracks whose title or artist contains this text (any case), or null.</param>
/// <param name="Max">At most this many rows.</param>
/// <param name="OldestFirst">Order: oldest first instead of newest first.</param>
/// <param name="ContinueAfter">For the next page: the last play of the previous page (exclusive).</param>
public sealed record HistoryQuery(
    DateTimeOffset Since,
    string? Search = null,
    int Max = 200,
    bool OldestFirst = false,
    DateTimeOffset? ContinueAfter = null);

/// <summary>A summary of the history in a period.</summary>
/// <param name="Plays">How many times anything was played.</param>
/// <param name="Tracks">How many different tracks.</param>
/// <param name="Listened">Time listened (track lengths added up).</param>
public sealed record HistoryStats(int Plays, int Tracks, TimeSpan Listened);
