using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using YtMusicPlayer.Core.Abstractions;

namespace YtMusicPlayer.YouTube.Playback;

/// <summary>
/// Facts from a video's watch page: the loudness YouTube publishes ("loudnessDb", the value
/// YouTube itself uses to turn loud videos down) and the view count.
/// </summary>
/// <remarks>
/// Both come from the same page, so one download serves volume levelling and the "123M views" in
/// the player - before, each fetched the page on its own, two big downloads at every track start,
/// next to the audio itself. The page is read only until the values appear (the first few hundred
/// kilobytes) and two requests for the same video at the same time share one download.
/// Loudness is kept in a small file (it never changes); views are kept for the session.
/// </remarks>
public sealed partial class YouTubeWatchPageService : ILoudnessService, IVideoStatsService
{
    private const int MaxCharsToRead = 2_000_000;
    private const int MaxCached = 5000;
    private const string ConsentCookie = "SOCS=CAISEwgDEgk0ODE3Nzk3MjQaAmVuIAEaBgiA_LyaBg";

    private readonly HttpClient _http;
    private readonly string? _cacheFile;
    private readonly ConcurrentDictionary<string, double?> _loudness;
    private readonly ConcurrentDictionary<string, long?> _views = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Task<PageFacts>> _inFlight = new(StringComparer.Ordinal);
    private readonly Lock _saveLock = new();

    /// <param name="http">Client for youtube.com.</param>
    /// <param name="cacheFile">Where known loudness values are kept between runs (null: memory only).</param>
    public YouTubeWatchPageService(HttpClient http, string? cacheFile)
    {
        _http = http;
        _cacheFile = cacheFile;
        _loudness = new ConcurrentDictionary<string, double?>(Load(cacheFile), StringComparer.Ordinal);
    }

    [GeneratedRegex("\"loudnessDb\":(-?\\d+(?:\\.\\d+)?)")]
    private static partial Regex LoudnessPattern();

    [GeneratedRegex("\"viewCount\":\"(\\d+)\"")]
    private static partial Regex ViewCountPattern();

    public async Task<double?> GetLoudnessDbAsync(string trackId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);
        if (_loudness.TryGetValue(trackId, out var known))
        {
            return known;
        }

        // A network error is not cached: it is tried again next time.
        var facts = await ReadPageAsync(trackId, cancellationToken).ConfigureAwait(false);
        return facts.LoudnessDb;
    }

    public async Task<long?> GetViewCountAsync(string trackId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);
        if (_views.TryGetValue(trackId, out var known))
        {
            return known;
        }

        var facts = await ReadPageAsync(trackId, cancellationToken).ConfigureAwait(false);
        return facts.Views;
    }

    /// <summary>The loudness in the page text, or null.</summary>
    public static double? Parse(string text)
    {
        var match = LoudnessPattern().Match(text);
        return match.Success ? double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>The view count in the page text ("viewCount":"123456"), or null.</summary>
    public static long? ParseViews(string text)
    {
        var match = ViewCountPattern().Match(text);
        return match.Success && long.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var views) ? views : null;
    }

    // One download per video at a time: the leveller and the player's numbers ask together. The
    // shared download is not cancelled by one caller giving up (the client's timeout bounds it).
    private Task<PageFacts> ReadPageAsync(string trackId, CancellationToken cancellationToken) =>
        _inFlight.GetOrAdd(trackId, FetchAndRememberAsync).WaitAsync(cancellationToken);

    private async Task<PageFacts> FetchAndRememberAsync(string trackId)
    {
        try
        {
            var facts = await FetchAsync(trackId, CancellationToken.None).ConfigureAwait(false);
            _views[trackId] = facts.Views;
            _loudness[trackId] = facts.LoudnessDb;
            Save();
            return facts;
        }
        finally
        {
            _inFlight.TryRemove(trackId, out _);
        }
    }

    private async Task<PageFacts> FetchAsync(string trackId, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://www.youtube.com/watch?v={Uri.EscapeDataString(trackId)}");
        request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36");
        request.Headers.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
        request.Headers.TryAddWithoutValidation("Cookie", ConsentCookie);

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var buffer = new char[32 * 1024];
        var window = new StringBuilder();
        double? loudness = null;
        long? views = null;
        var total = 0;
        int read;
        while (total < MaxCharsToRead && (read = await reader.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
            window.Append(buffer, 0, read);
            var text = window.ToString();
            loudness ??= Parse(text);
            views ??= ParseViews(text);
            if (loudness is not null && views is not null)
            {
                break;
            }

            // Keep a short tail, so a value split between two chunks is still found.
            if (window.Length > 64)
            {
                window.Remove(0, window.Length - 64);
            }
        }

        return new PageFacts(loudness, views);
    }

    private static Dictionary<string, double?> Load(string? file)
    {
        try
        {
            return file is not null && File.Exists(file)
                ? JsonSerializer.Deserialize(File.ReadAllText(file), WatchPageJsonContext.Default.DictionaryStringNullableDouble) ?? []
                : [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void Save()
    {
        if (_cacheFile is null)
        {
            return;
        }

        lock (_saveLock)
        {
            try
            {
                // An old file is simply trimmed: these values can always be fetched again.
                var entries = _loudness.Count > MaxCached ? _loudness.Take(MaxCached).ToDictionary() : _loudness.ToDictionary();
                File.WriteAllText(_cacheFile, JsonSerializer.Serialize(entries, WatchPageJsonContext.Default.DictionaryStringNullableDouble));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Not saved this time; the value stays in memory.
            }
        }
    }
}

[JsonSerializable(typeof(Dictionary<string, double?>))]
internal sealed partial class WatchPageJsonContext : JsonSerializerContext
{
}

/// <summary>What a watch page told: null where it said nothing.</summary>
internal readonly record struct PageFacts(double? LoudnessDb, long? Views);
