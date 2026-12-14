namespace YtMusicPlayer.Core.Abstractions;

/// <summary>What people search for that starts like the typed text (as under YouTube's search box).</summary>
public interface ISearchSuggestionService
{
    /// <summary>Suggestions for <paramref name="query"/>, best first; empty when there are none.</summary>
    /// <param name="query">The text typed so far.</param>
    /// <param name="language">Two-letter UI language ("uk", "en"); suggestions follow it.</param>
    /// <param name="cancellationToken">Cancelled when the user types on.</param>
    Task<IReadOnlyList<string>> GetSuggestionsAsync(string query, string language, CancellationToken cancellationToken = default);
}
