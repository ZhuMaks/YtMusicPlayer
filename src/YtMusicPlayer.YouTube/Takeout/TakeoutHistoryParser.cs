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
/// Reads the YouTube watch history exported with Google Takeout (JSON format) and keeps only music.
/// </summary>
/// <remarks>
/// <para>The YouTube Data API does not expose watch history, so a Takeout export is the only
/// official way to get it. The file can hold years of history, so it is read as a stream.</para>
/// <para>Takeout does not say whether a regular YouTube video is a song, so two passes are made:
/// the first collects "music channels" (everything played in YouTube Music, auto-generated
/// " - Topic" and VEVO channels, artists the user already has in the app); the second keeps a
/// regular video only if its channel is a music channel, its title carries an explicit music
/// marker, or it was watched several times and is titled "Artist - Song" (songs are replayed,
/// ordinary videos rarely are).</para>
/// </remarks>
public static partial class TakeoutHistoryParser
{
    private const string YouTubeMusicHeader = "YouTube Music";
    private const string TopicSuffix = " - Topic";
    private const int RepeatsThatMeanMusic = 3;

    // Takeout writes "Watched <title>" in the account language.
    private static readonly string[] s_watchedPrefixes =
    [
        "Ви дивилися відео ", "Ви дивилися ", "Ви переглянули ", "Ви слухали ", "Переглянуто: ", "Переглянуто ",
        "Watched ", "Вы смотрели видео ", "Вы посмотрели ", "Вы смотрели ", "Просмотрено: ", "Просмотрено ",
        "Obejrzano: ", "Angesehen: ", "Visto: ", "Vu : ", "Hai guardato ",
    ];

    // Title markers that almost only songs have.
    private static readonly string[] s_strongMusicMarkers =
    [
        "official music video", "official video", "official audio", "official lyric", "lyric video",
        "(lyrics)", "[lyrics]", "- lyrics", "(audio)", "[audio]", "(visualizer)", "official visualizer",
        "【mv】", "[mv]", "(mv)", " mv)", "music video",
    ];

    /// <summary>Parses watch-history.json.</summary>
    /// <param name="json">The file.</param>
    /// <param name="knownArtists">Artists the user already listens to in the app (help to recognise music).</param>
    /// <param name="cancellationToken">Token to cancel reading.</param>
    /// <exception cref="FormatException">The file is not a Takeout history in JSON format.</exception>
    public static async Task<TakeoutHistory> ParseAsync(
        Stream json,
        IEnumerable<string>? knownArtists = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(json);

        var entries = new List<Candidate>();
        var total = 0;
        try
        {
            // The file is one big JSON array: entries are deserialized one by one as they are read.
            await foreach (var entry in JsonSerializer.DeserializeAsyncEnumerable(
                json, GoogleJsonContext.Default.TakeoutEntry, cancellationToken).ConfigureAwait(false))
            {
                total++;
                if (entry is not null && ToCandidate(entry) is { } candidate)
                {
                    entries.Add(candidate);
                }
            }
        }
        catch (JsonException ex)
        {
            throw new FormatException(
                "The file is not a YouTube history in JSON format. In Google Takeout choose the JSON format for history.", ex);
        }

        // Pass 1: which channels make music, and how often each video was watched.
        var musicChannels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var artist in knownArtists ?? [])
        {
            musicChannels.Add(NormalizeChannel(artist));
        }

        foreach (var entry in entries.Where(e => e.FromYouTubeMusic || IsMusicChannel(e.Channel)))
        {
            musicChannels.Add(NormalizeChannel(entry.Channel));
        }

        var watchCounts = entries.GroupBy(e => e.VideoId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

        // Pass 2: keep the music.
        var plays = entries
            .Where(e => IsMusic(e, musicChannels, watchCounts))
            .Select(ToPlay)
            .ToList();

        return new TakeoutHistory(plays, total);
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

    private static Candidate? ToCandidate(TakeoutEntry entry)
    {
        // Ads ("From Google Ads") and removed videos (no link) are skipped.
        if (entry.Time is not { } time || entry.Details is { Count: > 0 } || VideoIdFromUrl(entry.TitleUrl) is not { } videoId)
        {
            return null;
        }

        var title = StripWatchedPrefix(entry.Title ?? string.Empty);
        if (title.Length == 0)
        {
            return null;
        }

        var channel = entry.Subtitles is [var first, ..] ? first.Name ?? string.Empty : string.Empty;
        return new Candidate(videoId, title, channel, time, entry.Header == YouTubeMusicHeader);
    }

    private static bool IsMusic(Candidate entry, HashSet<string> musicChannels, Dictionary<string, int> watchCounts)
    {
        if (entry.FromYouTubeMusic || IsMusicChannel(entry.Channel))
        {
            return true;
        }

        if (entry.Channel.Length > 0 && musicChannels.Contains(NormalizeChannel(entry.Channel)))
        {
            return true;
        }

        if (s_strongMusicMarkers.Any(m => entry.Title.Contains(m, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return watchCounts[entry.VideoId] >= RepeatsThatMeanMusic && entry.Title.Contains(" - ", StringComparison.Ordinal);
    }

    private static PlayRecord ToPlay(Candidate entry)
    {
        var (artist, title) = TrackTitleParser.Parse(entry.Title, entry.Channel);

        // Takeout has no duration; it becomes known when the track is played.
        var track = new Track(entry.VideoId, title, artist, TimeSpan.Zero, VideoMapper.ThumbnailUrl(entry.VideoId));
        return new PlayRecord(track, entry.Time);
    }

    private static bool IsMusicChannel(string channel) =>
        channel.EndsWith(TopicSuffix, StringComparison.Ordinal) || channel.Contains("VEVO", StringComparison.Ordinal);

    // "Imagine Dragons - Topic", "ImagineDragonsVEVO" and "Imagine Dragons" are one artist.
    private static string NormalizeChannel(string channel)
    {
        var name = channel.EndsWith(TopicSuffix, StringComparison.Ordinal) ? channel[..^TopicSuffix.Length] : channel;
        name = name.Replace("VEVO", string.Empty, StringComparison.Ordinal).Replace("Official", string.Empty, StringComparison.OrdinalIgnoreCase);
        return SpacesRegex().Replace(name, string.Empty).ToUpperInvariant();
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

    // Video ids are 11 characters of [A-Za-z0-9_-], after "v=" or "youtu.be/".
    [GeneratedRegex(@"(?:[?&]v=|youtu\.be/)(?<id>[A-Za-z0-9_-]{11})")]
    private static partial Regex VideoIdRegex();

    [GeneratedRegex(@"[\s\-_.]+")]
    private static partial Regex SpacesRegex();

    private sealed record Candidate(string VideoId, string Title, string Channel, DateTimeOffset Time, bool FromYouTubeMusic);
}
