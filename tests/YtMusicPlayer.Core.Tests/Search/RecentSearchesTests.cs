using YtMusicPlayer.Core.Search;

namespace YtMusicPlayer.Core.Tests.Search;

public class RecentSearchesTests
{
    [Fact]
    public void Add_PutsNewestFirst()
    {
        var recent = new RecentSearches();

        recent.Add("hades");
        recent.Add("powerwolf");

        Assert.Equal(["powerwolf", "hades"], recent.Items);
    }

    [Fact]
    public void Add_RepeatedQuery_MovesToTop_IgnoringCaseAndSpaces()
    {
        var recent = new RecentSearches(["powerwolf", "hades"]);

        recent.Add("  HADES  ");

        Assert.Equal(["HADES", "powerwolf"], recent.Items);
    }

    [Fact]
    public void Add_BlankQuery_IsIgnored()
    {
        var recent = new RecentSearches();

        recent.Add("   ");

        Assert.Empty(recent.Items);
    }

    [Fact]
    public void KeepsOnlyTheLatestQueries()
    {
        var recent = new RecentSearches();

        for (var i = 0; i < RecentSearches.MaxCount + 5; i++)
        {
            recent.Add($"q{i}");
        }

        Assert.Equal(RecentSearches.MaxCount, recent.Items.Count);
        Assert.Equal($"q{RecentSearches.MaxCount + 4}", recent.Items[0]);
    }

    [Fact]
    public void RemoveAndClear()
    {
        var recent = new RecentSearches(["a", "b", "c"]);

        recent.Remove("B");
        Assert.Equal(["a", "c"], recent.Items);

        recent.Clear();
        Assert.Empty(recent.Items);
    }

    [Fact]
    public void SavedList_IsCleanedUp()
    {
        var recent = new RecentSearches(["a", " ", "A", "b"]);

        Assert.Equal(["a", "b"], recent.Items);
    }
}
