namespace YtMusicPlayer.Core.Search;

/// <summary>
/// The latest search queries, newest first: a repeated query moves to the top instead of
/// appearing twice, and only the last <see cref="MaxCount"/> are kept.
/// </summary>
/// <remarks>Pure logic; the app saves <see cref="Items"/> between launches.</remarks>
public sealed class RecentSearches
{
    /// <summary>How many queries are remembered.</summary>
    public const int MaxCount = 15;

    private readonly List<string> _items = [];

    /// <summary>Creates the list from saved queries (newest first).</summary>
    public RecentSearches(IEnumerable<string>? saved = null)
    {
        foreach (var query in saved ?? [])
        {
            if (Normalize(query) is { } clean && !Contains(clean))
            {
                _items.Add(clean);
            }
        }

        Trim();
    }

    /// <summary>Queries, newest first.</summary>
    public IReadOnlyList<string> Items => _items;

    /// <summary>Puts <paramref name="query"/> on top. Blank queries are ignored.</summary>
    public void Add(string query)
    {
        if (Normalize(query) is not { } clean)
        {
            return;
        }

        _items.RemoveAll(q => string.Equals(q, clean, StringComparison.OrdinalIgnoreCase));
        _items.Insert(0, clean);
        Trim();
    }

    /// <summary>Forgets one query.</summary>
    public void Remove(string query) =>
        _items.RemoveAll(q => string.Equals(q, query, StringComparison.OrdinalIgnoreCase));

    /// <summary>Forgets all queries.</summary>
    public void Clear() => _items.Clear();

    /// <summary>
    /// Trims the query and collapses extra spaces: "  daft   punk " and "daft punk" are one query.
    /// Null for a blank query.
    /// </summary>
    public static string? Normalize(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        return string.Join(' ', query.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Identity of a query regardless of letter case ("Daft Punk" = "daft punk").</summary>
    public static string Key(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.ToUpperInvariant();
    }

    private bool Contains(string query) =>
        _items.Exists(q => string.Equals(q, query, StringComparison.OrdinalIgnoreCase));

    private void Trim()
    {
        if (_items.Count > MaxCount)
        {
            _items.RemoveRange(MaxCount, _items.Count - MaxCount);
        }
    }
}
