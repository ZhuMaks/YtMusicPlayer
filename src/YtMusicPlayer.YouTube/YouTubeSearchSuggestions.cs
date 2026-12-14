using System.Text;
using System.Text.Json;
using YtMusicPlayer.Core.Abstractions;

namespace YtMusicPlayer.YouTube;

/// <summary>
/// YouTube's search suggestions, from the same public endpoint that feeds the suggestions under
/// YouTube's search box (no API key, no quota). The answer is a small JSON array:
/// <c>["kala", ["kalafina", "kalafina magia", ...], ...]</c>.
/// </summary>
public sealed class YouTubeSearchSuggestions(HttpClient http) : ISearchSuggestionService
{
    public async Task<IReadOnlyList<string>> GetSuggestionsAsync(string query, string language, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        // ds=yt: YouTube's suggestions (not Google web search); ie/oe: UTF-8 both ways (otherwise
        // non-Latin text comes back in a legacy encoding).
        var url = "https://suggestqueries.google.com/complete/search?client=firefox&ds=yt&ie=utf-8&oe=utf-8"
            + "&hl=" + Uri.EscapeDataString(language)
            + "&q=" + Uri.EscapeDataString(query.Trim());

        var bytes = await http.GetByteArrayAsync(new Uri(url), cancellationToken).ConfigureAwait(false);
        return Parse(Encoding.UTF8.GetString(bytes));
    }

    /// <summary>The suggestions in an answer; empty for anything unexpected.</summary>
    public static IReadOnlyList<string> Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() < 2 || root[1].ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            return root[1].EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.String)
                .Select(e => e.GetString()!)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
