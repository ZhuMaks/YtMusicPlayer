using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Lyrics;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube.Lyrics;

/// <summary>Lyrics from LRCLIB (lrclib.net), a free and open lyrics database with synced lyrics.</summary>
/// <remarks>
/// Order of attempts: an exact match by title, artist and duration (LRCLIB matches the duration
/// within about two seconds); a search by title and artist; a search by the title alone (YouTube
/// channel names often differ from the real artist). Synced lyrics win over plain ones.
/// </remarks>
public sealed class LrcLibLyricsService : ILyricsService
{
    private static readonly Uri s_api = new("https://lrclib.net/api/");
    private static readonly TimeSpan s_durationTolerance = TimeSpan.FromSeconds(3);

    private readonly HttpClient _http;

    // One request per track while the app runs; failures are not kept, so they are tried again later.
    private readonly ConcurrentDictionary<string, Task<TrackLyrics?>> _cache = new(StringComparer.Ordinal);

    public LrcLibLyricsService(HttpClient http)
    {
        _http = http;
    }

    public Task<TrackLyrics?> GetLyricsAsync(Track track, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(track);

        // The shared request is not cancelled by one caller leaving the page; the caller just stops waiting.
        return _cache.GetOrAdd(track.Id, _ => LoadAsync(track)).WaitAsync(cancellationToken);
    }

    private async Task<TrackLyrics?> LoadAsync(Track track)
    {
        try
        {
            var seconds = (int)Math.Round(track.Duration.TotalSeconds);
            if (seconds > 0)
            {
                var exact = await GetAsync<LrcLibRecord>(
                    $"get?track_name={Escape(track.Title)}&artist_name={Escape(track.Artist)}&duration={seconds.ToString(CultureInfo.InvariantCulture)}",
                    LrcLibJsonContext.Default.LrcLibRecord).ConfigureAwait(false);
                if (ToLyrics(exact) is { } lyrics)
                {
                    return lyrics;
                }
            }

            var byArtist = await GetAsync($"search?track_name={Escape(track.Title)}&artist_name={Escape(track.Artist)}", LrcLibJsonContext.Default.LrcLibRecordArray).ConfigureAwait(false);
            if (ToLyrics(Pick(byArtist, track.Duration)) is { } found)
            {
                return found;
            }

            var byTitle = await GetAsync($"search?q={Escape(track.Title)}", LrcLibJsonContext.Default.LrcLibRecordArray).ConfigureAwait(false);
            return ToLyrics(Pick(byTitle, track.Duration));
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            _cache.TryRemove(track.Id, out _);
            return null;
        }
    }

    // Records with lyrics, close in length when the length is known; synced ones first.
    private static LrcLibRecord? Pick(LrcLibRecord[]? records, TimeSpan duration) =>
        records?
            .Where(r => !r.Instrumental && (r.SyncedLyrics is not null || r.PlainLyrics is not null))
            .Where(r => duration == TimeSpan.Zero || (TimeSpan.FromSeconds(r.Duration) - duration).Duration() <= s_durationTolerance)
            .OrderByDescending(r => r.SyncedLyrics is not null)
            .FirstOrDefault();

    private static TrackLyrics? ToLyrics(LrcLibRecord? record)
    {
        if (record is null || record.Instrumental)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(record.SyncedLyrics) && LrcParser.Parse(record.SyncedLyrics) is { Count: > 0 } synced)
        {
            return new TrackLyrics(synced, IsSynced: true);
        }

        if (!string.IsNullOrWhiteSpace(record.PlainLyrics))
        {
            var lines = record.PlainLyrics.Split('\n').Select(l => new LyricLine(TimeSpan.Zero, l.TrimEnd('\r'))).ToList();
            return new TrackLyrics(lines, IsSynced: false);
        }

        return null;
    }

    private async Task<T?> GetAsync<T>(string relativeUrl, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
        where T : class
    {
        using var response = await _http.GetAsync(new Uri(s_api, relativeUrl)).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(typeInfo).ConfigureAwait(false);
    }

    private static string Escape(string value) => Uri.EscapeDataString(value);
}

/// <summary>A record of the LRCLIB API (only the fields the app uses).</summary>
internal sealed record LrcLibRecord(
    string? TrackName,
    string? ArtistName,
    double Duration,
    bool Instrumental,
    string? PlainLyrics,
    string? SyncedLyrics);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LrcLibRecord))]
[JsonSerializable(typeof(LrcLibRecord[]))]
internal sealed partial class LrcLibJsonContext : JsonSerializerContext
{
}
