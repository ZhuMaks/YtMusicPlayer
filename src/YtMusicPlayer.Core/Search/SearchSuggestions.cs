namespace YtMusicPlayer.Core.Search;

/// <summary>One line of the suggestion list.</summary>
/// <param name="Text">What to search for.</param>
/// <param name="IsOwn">True for the user's own earlier query, false for YouTube's suggestion.</param>
public sealed record SearchSuggestion(string Text, bool IsOwn);

/// <summary>
/// The list shown under the search box while typing: the user's own earlier queries that match
/// first (they are what one usually searches again), then YouTube's suggestions, without repeats.
/// </summary>
public static class SearchSuggestions
{
    /// <summary>How many lines are shown.</summary>
    public const int MaxCount = 8;

    /// <summary>At most this many of the user's own queries, so YouTube's still show.</summary>
    public const int MaxOwn = 3;

    /// <param name="typed">The text in the search box.</param>
    /// <param name="history">The user's recent queries, newest first.</param>
    /// <param name="suggested">YouTube's suggestions, best first (may be empty: offline).</param>
    public static IReadOnlyList<SearchSuggestion> Merge(string typed, IEnumerable<string> history, IEnumerable<string> suggested)
    {
        if (RecentSearches.Normalize(typed) is not { } text)
        {
            return [];
        }

        // Own queries that start with the text come before those that merely contain it.
        var own = history
            .Where(q => q.Contains(text, StringComparison.OrdinalIgnoreCase) && !q.Equals(text, StringComparison.OrdinalIgnoreCase))
            .OrderBy(q => q.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .Take(MaxOwn)
            .Select(q => new SearchSuggestion(q, IsOwn: true));

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { text };
        var result = new List<SearchSuggestion>(MaxCount);
        foreach (var item in own.Concat(suggested.Select(s => new SearchSuggestion(s.Trim(), IsOwn: false))))
        {
            if (item.Text.Length > 0 && seen.Add(item.Text))
            {
                result.Add(item);
                if (result.Count == MaxCount)
                {
                    break;
                }
            }
        }

        return result;
    }
}
