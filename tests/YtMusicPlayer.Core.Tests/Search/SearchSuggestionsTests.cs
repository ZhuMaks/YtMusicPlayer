using YtMusicPlayer.Core.Search;

namespace YtMusicPlayer.Core.Tests.Search;

public sealed class SearchSuggestionsTests
{
    [Fact]
    public void OwnQueriesComeFirst_ThenYouTubes_WithoutRepeats()
    {
        var items = SearchSuggestions.Merge(
            "kala",
            history: ["queen", "kalafina magia", "the kalafina live"],
            suggested: ["kalafina", "Kalafina Magia", "kalafina lacrimosa"]);

        Assert.Equal(
            [("kalafina magia", true), ("the kalafina live", true), ("kalafina", false), ("kalafina lacrimosa", false)],
            items.Select(i => (i.Text, i.IsOwn)));
    }

    [Fact]
    public void OwnQueriesStartingWithTheText_ComeBeforeThoseContainingIt()
    {
        var items = SearchSuggestions.Merge("magia", ["kalafina magia", "magia kalafina"], []);

        Assert.Equal(["magia kalafina", "kalafina magia"], items.Select(i => i.Text));
    }

    [Fact]
    public void TheTypedTextItself_IsNotSuggested() =>
        Assert.Empty(SearchSuggestions.Merge("Queen ", ["queen"], ["QUEEN"]));

    [Fact]
    public void TheListIsShort()
    {
        var items = SearchSuggestions.Merge(
            "a",
            history: ["a1", "a2", "a3", "a4", "a5"],
            suggested: Enumerable.Range(0, 20).Select(i => "ab" + i));

        Assert.Equal(SearchSuggestions.MaxCount, items.Count);
        Assert.Equal(SearchSuggestions.MaxOwn, items.Count(i => i.IsOwn));
    }

    [Fact]
    public void ABlankBox_HasNoSuggestions() => Assert.Empty(SearchSuggestions.Merge("  ", ["a"], ["b"]));
}
