using System.Globalization;

namespace YtMusicPlayer.Converters;

/// <summary>Formats durations the way music players do: 3:07 or 1:02:45.</summary>
public static class TimeFormatter
{
    public static string Format(TimeSpan time) => time.TotalHours >= 1
        ? time.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
        : time.ToString(@"m\:ss", CultureInfo.InvariantCulture);
}
