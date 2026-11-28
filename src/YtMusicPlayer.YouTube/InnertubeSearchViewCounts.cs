using System.Text;
using System.Text.Json;
using YtMusicPlayer.Core.Abstractions;

namespace YtMusicPlayer.YouTube;

/// <summary>
/// Asks YouTube's own search (the "innertube" API the website uses) for the view counts of the
/// results. YoutubeExplode's search does not pass them on, and one search request gives them for
/// all results at once. Anything unexpected gives an empty answer, never an error.
/// </summary>
public sealed class InnertubeSearchViewCounts(HttpClient http) : ISearchViewCounts
{
    private const string Endpoint = "https://www.youtube.com/youtubei/v1/search?prettyPrint=false";

    public async Task<IReadOnlyDictionary<string, long>> GetAsync(string query, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        try
        {
            // English texts ("1,234,567 views"): one format to read, whatever the app's language.
            // Written by hand (no reflection), so it survives trimming of the release build.
            var body = "{\"context\":{\"client\":{\"clientName\":\"WEB\",\"clientVersion\":\"2.20250101.00.00\",\"hl\":\"en\",\"gl\":\"US\"}},\"query\":\""
                + JsonEncodedText.Encode(query) + "\"}";
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await http.PostAsync(Endpoint, content, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new Dictionary<string, long>();
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return SearchViewCountParser.Parse(json);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new Dictionary<string, long>();
        }
    }
}

/// <summary>Reads video ids and view counts out of a YouTube search response.</summary>
public static class SearchViewCountParser
{
    public static IReadOnlyDictionary<string, long> Parse(string json)
    {
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        try
        {
            using var document = JsonDocument.Parse(json);
            Walk(document.RootElement, result);
        }
        catch (JsonException)
        {
            // Not JSON (an error page): no counts.
        }

        return result;
    }

    /// <summary>
    /// "1,234,567 views", "1.2M views" or "987K views" as a number; null for "No views" and live
    /// counters ("watching").
    /// </summary>
    public static long? ParseCount(string text)
    {
        if (!text.Contains("view", StringComparison.OrdinalIgnoreCase) || text.StartsWith("No ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var i = 0;
        while (i < text.Length && char.IsWhiteSpace(text[i]))
        {
            i++;
        }

        var start = i;
        while (i < text.Length && (char.IsAsciiDigit(text[i]) || text[i] is ',' or '.'))
        {
            i++;
        }

        if (i == start)
        {
            return null;
        }

        var number = text[start..i];

        // A short form ends in K, M or B, and its dot is a decimal point; otherwise dots and
        // commas only group the thousands.
        var multiplier = i < text.Length ? char.ToUpperInvariant(text[i]) switch
        {
            'K' => 1_000L,
            'M' => 1_000_000L,
            'B' => 1_000_000_000L,
            _ => 1L,
        } : 1L;

        if (multiplier > 1)
        {
            return decimal.TryParse(number.Replace(",", string.Empty, StringComparison.Ordinal), System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var value)
                ? (long)(value * multiplier)
                : null;
        }

        var digits = number.Replace(",", string.Empty, StringComparison.Ordinal).Replace(".", string.Empty, StringComparison.Ordinal);
        return long.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var count) ? count : null;
    }

    // The results sit deep in nested "sections"; every videoRenderer anywhere is a video.
    private static void Walk(JsonElement element, Dictionary<string, long> result)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("videoRenderer", out var video)
                && video.TryGetProperty("videoId", out var id) && id.ValueKind == JsonValueKind.String
                && video.TryGetProperty("viewCountText", out var countText)
                && ParseCount(TextOf(countText)) is { } count)
            {
                result[id.GetString()!] = count;
            }

            // The newer card layout: a "lockup" whose metadata texts include "1.2M views".
            if (element.TryGetProperty("lockupViewModel", out var lockup)
                && lockup.TryGetProperty("contentId", out var contentId) && contentId.ValueKind == JsonValueKind.String
                && lockup.TryGetProperty("contentType", out var type) && type.GetString()?.Contains("VIDEO", StringComparison.Ordinal) == true
                && FirstViewCount(lockup) is { } lockupCount)
            {
                result[contentId.GetString()!] = lockupCount;
            }

            foreach (var property in element.EnumerateObject())
            {
                Walk(property.Value, result);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                Walk(item, result);
            }
        }
    }

    private static long? FirstViewCount(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                return element.GetString() is { } text ? ParseCount(text) : null;
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (FirstViewCount(property.Value) is { } found)
                    {
                        return found;
                    }
                }

                return null;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    if (FirstViewCount(item) is { } found)
                    {
                        return found;
                    }
                }

                return null;
            default:
                return null;
        }
    }

    // YouTube texts are {"simpleText": "..."} or {"runs": [{"text": "..."}, ...]}.
    private static string TextOf(JsonElement text)
    {
        if (text.TryGetProperty("simpleText", out var simple) && simple.ValueKind == JsonValueKind.String)
        {
            return simple.GetString() ?? string.Empty;
        }

        return text.TryGetProperty("runs", out var runs) && runs.ValueKind == JsonValueKind.Array
            ? string.Concat(runs.EnumerateArray().Select(r => r.TryGetProperty("text", out var t) ? t.GetString() : null))
            : string.Empty;
    }
}
