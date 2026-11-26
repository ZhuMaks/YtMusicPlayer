using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using YtMusicPlayer.Core.Abstractions;

namespace YtMusicPlayer.YouTube.Playback;

/// <summary>
/// Reads the loudness YouTube publishes for every video ("loudnessDb" in the watch page's player
/// data, the value YouTube itself uses to turn loud videos down).
/// </summary>
/// <remarks>
/// The page is read only until the value appears (usually the first few hundred kilobytes) and
/// the result is kept in a small file, so each track costs one request once, ever.
/// </remarks>
public sealed partial class YouTubeLoudnessService : ILoudnessService
{
    private const int MaxCharsToRead = 2_000_000;
    private const int MaxCached = 5000;
    private const string ConsentCookie = "SOCS=CAISEwgDEgk0ODE3Nzk3MjQaAmVuIAEaBgiA_LyaBg";

    private readonly HttpClient _http;
    private readonly string? _cacheFile;
    private readonly ConcurrentDictionary<string, double?> _cache;
    private readonly Lock _saveLock = new();

    /// <param name="http">Client for youtube.com.</param>
    /// <param name="cacheFile">Where to keep found values between runs (null: memory only).</param>
    public YouTubeLoudnessService(HttpClient http, string? cacheFile)
    {
        _http = http;
        _cacheFile = cacheFile;
        _cache = new ConcurrentDictionary<string, double?>(Load(cacheFile), StringComparer.Ordinal);
    }

    [GeneratedRegex("\"loudnessDb\":(-?\\d+(?:\\.\\d+)?)")]
    private static partial Regex LoudnessPattern();

    public async Task<double?> GetLoudnessDbAsync(string trackId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);

        if (_cache.TryGetValue(trackId, out var known))
        {
            return known;
        }

        // A network error is not cached: it is tried again next time.
        var value = await FetchAsync(trackId, cancellationToken).ConfigureAwait(false);
        _cache[trackId] = value;
        Save();
        return value;
    }

    /// <summary>The loudness in a piece of the watch page, or null.</summary>
    public static double? Parse(string text)
    {
        var match = LoudnessPattern().Match(text);
        return match.Success ? double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    private async Task<double?> FetchAsync(string trackId, CancellationToken cancellationToken)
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
        var total = 0;
        int read;
        while (total < MaxCharsToRead && (read = await reader.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
            window.Append(buffer, 0, read);
            if (Parse(window.ToString()) is { } value)
            {
                return value;
            }

            // Keep a short tail, so a value split between two chunks is still found.
            if (window.Length > 64)
            {
                window.Remove(0, window.Length - 64);
            }
        }

        return null;
    }

    private static Dictionary<string, double?> Load(string? file)
    {
        try
        {
            return file is not null && File.Exists(file)
                ? JsonSerializer.Deserialize(File.ReadAllText(file), LoudnessJsonContext.Default.DictionaryStringNullableDouble) ?? []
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
                var entries = _cache.Count > MaxCached ? _cache.Take(MaxCached).ToDictionary() : _cache.ToDictionary();
                File.WriteAllText(_cacheFile, JsonSerializer.Serialize(entries, LoudnessJsonContext.Default.DictionaryStringNullableDouble));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Not saved this time; the value stays in memory.
            }
        }
    }
}

[JsonSerializable(typeof(Dictionary<string, double?>))]
internal sealed partial class LoudnessJsonContext : JsonSerializerContext
{
}
