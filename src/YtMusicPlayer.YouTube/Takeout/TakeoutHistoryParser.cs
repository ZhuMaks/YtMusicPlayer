using System.Text.Json;
using System.Text.RegularExpressions;
using YtMusicPlayer.Core.Metadata;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube.Takeout;

/// <summary>Result of reading a Takeout history file.</summary>
/// <param name="Plays">Music plays found in the file.</param>
/// <param name="TotalEntries">All entries in the file (videos, ads, ...).</param>
public sealed record TakeoutHistory(IReadOnlyList<PlayRecord> Plays, int TotalEntries);

/// <summary>
/// Reads the YouTube watch history exported with Google Takeout (JSON format) and keeps the
/// music: everything from YouTube Music, and YouTube videos that look like songs.
/// </summary>
/// <remarks>
/// The YouTube Data API does not expose watch history, so a Takeout export is the only
/// official way to get it. The file can be tens of megabytes, so it is read as a stream.
/// </remarks>
public static partial class TakeoutHistoryParser
{
    private const string YouTubeMusicHeader = "YouTube Music";

    // Takeout writes "Watched <title>" in the account language.
    private static readonly string[] s_watchedPrefixes =
    [
        "Watched ", "Переглянуто: ", "Переглянуто ", "Просмотрено: ", "Просмотрено ",
        "Obejrzano: ", "Angesehen: ", "Visto: ", "Vu : ", "Hai guardato ",
    ];

    // Words in channel names / titles that say "this is a song" for videos on regular YouTube.
    private static readonly string[] s_musicMarkers =
    [
        " - Topic", "VEVO", "Official Music Video", "Official Video", "Official Audio", "Music Video",
        "Lyric Video", "Lyrics", "(Audio)", "[Audio]", "(feat.", "(ft.", " ft. ", " feat. ", "Records", "Music",
    ];

    /// <summary>Parses watch-history.json.</summary>
    /// <exception cref="FormatException">The file is not a Takeout history in JSON format.</exception>
    public static async Task<TakeoutHistory> ParseAsync(Stream json, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(json);

        var plays = new List<PlayRecord>();
        var total = 0;
        try
        {
            // The file is one big JSON array: entries are deserialized one by one as they are read.
            await foreach (var entry in JsonSerializer.DeserializeAsyncEnumerable(
                json, GoogleJsonContext.Default.TakeoutEntry, cancellationToken).ConfigureAwait(false))
            {
                total++;
                if (entry is not null && ToPlay(entry) is { } play)
                {
                    plays.Add(play);
                }
            }
        }
        catch (JsonException ex)
        {
            throw new FormatException(
                "The file is not a YouTube history in JSON format. In Google Takeout choose the JSON format for history.", ex);
        }

        return new TakeoutHistory(plays, total);
    }

    private static PlayRecord? ToPlay(TakeoutEntry entry)
    {
        // Ads ("From Google Ads") and removed videos (no link) are skipped.
        if (entry.Time is not { } time || entry.Details is { Count: > 0 } || VideoIdFromUrl(entry.TitleUrl) is not { } videoId)
        {
            return null;
        }

        var title = StripWatchedPrefix(entry.Title ?? string.Empty);
        var channel = entry.Subtitles is [var first, ..] ? first.Name ?? string.Empty : string.Empty;

        var isMusic = entry.Header == YouTubeMusicHeader || LooksLikeMusic(title, channel);
        if (!isMusic || title.Length == 0)
        {
            return null;
        }

        var (artist, cleanTitle) = TrackTitleParser.Parse(title, channel);

        // Takeout has no duration; it becomes known when the track is played.
        var track = new Track(videoId, cleanTitle, artist, TimeSpan.Zero, VideoMapper.ThumbnailUrl(videoId));
        return new PlayRecord(track, time);
    }

    /// <summary>Extracts the video id from watch URLs (youtube.com, music.youtube.com, youtu.be).</summary>
    public static string? VideoIdFromUrl(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return null;
        }

        var match = VideoIdRegex().Match(url);
        return match.Success ? match.Groups["id"].Value : null;
    }

    private static string StripWatchedPrefix(string title)
    {
        foreach (var prefix in s_watchedPrefixes)
        {
            if (title.StartsWith(prefix, StringComparison.Ordinal))
            {
                return title[prefix.Length..].Trim();
            }
        }

        return title.Trim();
    }

    private static bool LooksLikeMusic(string title, string channel) =>
        s_musicMarkers.Any(m => channel.Contains(m, StringComparison.OrdinalIgnoreCase) || title.Contains(m, StringComparison.OrdinalIgnoreCase))
        || title.Contains(" - ", StringComparison.Ordinal);

    // Video ids are 11 characters of [A-Za-z0-9_-], after "v=" or "youtu.be/".
    [GeneratedRegex(@"(?:[?&]v=|youtu\.be/)(?<id>[A-Za-z0-9_-]{11})")]
    private static partial Regex VideoIdRegex();
}
