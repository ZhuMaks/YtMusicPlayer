using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Sync;

/// <summary>All plays of one calendar month (UTC), one cloud file per month.</summary>
/// <remarks>
/// Splitting the history keeps every sync small: plays are only ever added to the current month,
/// so old months never change and are downloaded once per device.
/// </remarks>
public sealed record HistoryMonthSnapshot
{
    public const int CurrentFormatVersion = 1;

    public int FormatVersion { get; init; } = CurrentFormatVersion;

    /// <summary>"yyyy-MM", see <see cref="SyncFiles.MonthKey(int, int)"/>.</summary>
    public string Month { get; init; } = string.Empty;

    public IReadOnlyList<Track> Tracks { get; init; } = [];

    /// <summary>Newest first.</summary>
    public IReadOnlyList<SyncedPlay> Plays { get; init; } = [];
}
