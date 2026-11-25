using System.Globalization;

namespace YtMusicPlayer.Core.Sync;

/// <summary>Names of the files in the cloud folder.</summary>
public static class SyncFiles
{
    /// <summary>Likes, playlists, deletions (<see cref="LibrarySnapshot"/>).</summary>
    public const string Library = "library.json.gz";

    private const string HistoryPrefix = "history-";
    private const string Extension = ".json.gz";

    /// <summary>"2026-11" for November 2026.</summary>
    public static string MonthKey(int year, int month) =>
        string.Create(CultureInfo.InvariantCulture, $"{year:D4}-{month:D2}");

    /// <summary>The month a moment belongs to (UTC).</summary>
    public static string MonthKey(DateTime utc) => MonthKey(utc.Year, utc.Month);

    /// <summary>First moment of the month, UTC.</summary>
    public static DateTime MonthStart(string monthKey) =>
        DateTime.SpecifyKind(DateTime.ParseExact(monthKey, "yyyy-MM", CultureInfo.InvariantCulture), DateTimeKind.Utc);

    /// <summary>"history-2026-11.json.gz".</summary>
    public static string HistoryMonth(string monthKey) => HistoryPrefix + monthKey + Extension;

    /// <summary>The month of a history file name, or null for other files.</summary>
    public static string? MonthOfHistoryFile(string fileName)
    {
        if (!fileName.StartsWith(HistoryPrefix, StringComparison.Ordinal) || !fileName.EndsWith(Extension, StringComparison.Ordinal))
        {
            return null;
        }

        var month = fileName[HistoryPrefix.Length..^Extension.Length];
        return DateTime.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? month : null;
    }
}
