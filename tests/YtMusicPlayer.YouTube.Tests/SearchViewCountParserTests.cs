using YtMusicPlayer.YouTube;

namespace YtMusicPlayer.YouTube.Tests;

public class SearchViewCountParserTests
{
    [Fact]
    public void ReadsTheCounts_OfEveryVideoInTheResults()
    {
        const string Json = """
            {"contents":{"sectionListRenderer":{"contents":[{"itemSectionRenderer":{"contents":[
              {"videoRenderer":{"videoId":"a1","viewCountText":{"simpleText":"1,234,567 views"}}},
              {"channelRenderer":{"channelId":"c"}},
              {"videoRenderer":{"videoId":"b2","viewCountText":{"runs":[{"text":"987"},{"text":" views"}]}}},
              {"videoRenderer":{"videoId":"live","viewCountText":{"runs":[{"text":"1,024"},{"text":" watching"}]}}},
              {"videoRenderer":{"videoId":"none","viewCountText":{"simpleText":"No views"}}}
            ]}}]}}}
            """;

        var counts = SearchViewCountParser.Parse(Json);

        Assert.Equal(2, counts.Count);
        Assert.Equal(1_234_567, counts["a1"]);
        Assert.Equal(987, counts["b2"]);
    }

    [Theory]
    [InlineData("12 views", 12L)]
    [InlineData("1.234.567 views", 1_234_567L)]
    [InlineData("1 view", 1L)]
    [InlineData("No views", null)]
    [InlineData("5 watching", null)]
    [InlineData("1.2M views", 1_200_000L)]
    [InlineData("987K views", 987_000L)]
    [InlineData("1.5B views", 1_500_000_000L)]
    public void ParsesCountTexts(string text, long? expected) =>
        Assert.Equal(expected, SearchViewCountParser.ParseCount(text));

    [Fact]
    public void ReadsTheNewerLockupCards()
    {
        const string Json = """
            {"items":[{"lockupViewModel":{"contentId":"v1","contentType":"LOCKUP_CONTENT_TYPE_VIDEO",
              "metadata":{"lockupMetadataViewModel":{"title":{"content":"Song"},"metadata":{"contentMetadataViewModel":{"metadataRows":[
                {"metadataParts":[{"text":{"content":"Artist"}}]},
                {"metadataParts":[{"text":{"content":"3.4M views"}},{"text":{"content":"2 years ago"}}]}]}}}}}},
              {"lockupViewModel":{"contentId":"PL1","contentType":"LOCKUP_CONTENT_TYPE_PLAYLIST",
              "metadata":{"text":{"content":"5 views"}}}}]}
            """;

        var counts = SearchViewCountParser.Parse(Json);

        Assert.Equal(3_400_000, Assert.Single(counts, c => c.Key == "v1").Value);
        Assert.False(counts.ContainsKey("PL1"));
    }

    [Fact]
    public void NotJson_GivesNoCounts() => Assert.Empty(SearchViewCountParser.Parse("<html>error</html>"));
}
