using System.Text.RegularExpressions;

namespace YtMusicPlayer.Core.Metadata;

/// <summary>
/// Extracts a clean artist and title from a YouTube video title and channel name.
/// </summary>
/// <example>
/// "Imagine Dragons - Believer (Official Music Video)" on channel "ImagineDragonsVEVO"
/// becomes ("Imagine Dragons", "Believer").
/// </example>
public static partial class TrackTitleParser
{
    // YouTube Music auto-generated channels: "Imagine Dragons - Topic".
    private const string TopicSuffix = " - Topic";
    private const string VevoSuffix = "VEVO";

    /// <summary>Returns the artist and the cleaned track title.</summary>
    public static (string Artist, string Title) Parse(string videoTitle, string channelTitle)
    {
        ArgumentNullException.ThrowIfNull(videoTitle);
        ArgumentNullException.ThrowIfNull(channelTitle);

        var title = NoiseRegex().Replace(videoTitle, string.Empty).Trim();

        if (channelTitle.EndsWith(TopicSuffix, StringComparison.Ordinal))
        {
            return (channelTitle[..^TopicSuffix.Length].Trim(), title);
        }

        var separator = SeparatorRegex().Match(title);
        if (separator.Success && separator.Index > 0)
        {
            var artist = title[..separator.Index].Trim();
            var name = title[(separator.Index + separator.Length)..].Trim();
            if (name.Length > 0)
            {
                return (artist, name);
            }
        }

        return (CleanChannel(channelTitle), title);
    }

    private static string CleanChannel(string channelTitle)
    {
        var channel = channelTitle.Trim();
        return channel.EndsWith(VevoSuffix, StringComparison.Ordinal) && channel.Length > VevoSuffix.Length
            ? channel[..^VevoSuffix.Length]
            : channel;
    }

    // " - ", " – " (en dash) or " — " (em dash) between artist and title.
    [GeneratedRegex(@"\s[-–—]\s")]
    private static partial Regex SeparatorRegex();

    // "(Official Video)", "[Official Music Video]", "(Lyrics)", "(Audio)", "(HD)", "(4K)" ...
    [GeneratedRegex(
        @"\s*[\(\[]\s*(official\s*(music\s*)?(video|audio|lyric\s*video|visuali[sz]er)|lyrics?(\s*video)?|audio|hd|hq|4k|mv)\s*[\)\]]",
        RegexOptions.IgnoreCase)]
    private static partial Regex NoiseRegex();
}
