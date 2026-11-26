using System.Globalization;
using System.Text.RegularExpressions;

namespace YtMusicPlayer.Core.Lyrics;

/// <summary>
/// Reads LRC, the common format of synced lyrics: every line starts with the time it is sung,
/// "[01:23.45] text". A line sung several times may carry several times: "[00:12.00][01:40.00] text".
/// </summary>
public static partial class LrcParser
{
    // minutes:seconds, seconds with an optional fraction ("[1:05]", "[01:05.3]", "[01:05.30]", "[01:05:30]").
    [GeneratedRegex(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]")]
    private static partial Regex TimeTag();

    public static IReadOnlyList<LyricLine> Parse(string lrc)
    {
        ArgumentNullException.ThrowIfNull(lrc);

        var lines = new List<LyricLine>();
        foreach (var raw in lrc.Split('\n'))
        {
            var tags = TimeTag().Matches(raw);
            if (tags.Count == 0)
            {
                continue; // metadata such as "[ar: Artist]", or plain text without a time
            }

            // The text follows the last time tag; an empty one is an instrumental pause.
            var last = tags[^1];
            var text = raw[(last.Index + last.Length)..].Trim();
            foreach (Match tag in tags)
            {
                lines.Add(new LyricLine(ToTime(tag), text.Length == 0 ? "♪" : text));
            }
        }

        return lines.OrderBy(l => l.Time).ToList();
    }

    private static TimeSpan ToTime(Match tag)
    {
        var minutes = int.Parse(tag.Groups[1].Value, CultureInfo.InvariantCulture);
        var seconds = int.Parse(tag.Groups[2].Value, CultureInfo.InvariantCulture);

        // ".3" is 300 ms, ".30" is 300 ms, ".305" is 305 ms.
        var fraction = tag.Groups[3].Success ? tag.Groups[3].Value.PadRight(3, '0') : "0";
        var milliseconds = int.Parse(fraction, CultureInfo.InvariantCulture);

        return new TimeSpan(0, 0, minutes, seconds, milliseconds);
    }
}
