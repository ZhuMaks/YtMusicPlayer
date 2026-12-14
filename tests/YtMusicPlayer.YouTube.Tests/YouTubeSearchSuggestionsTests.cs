namespace YtMusicPlayer.YouTube.Tests;

public sealed class YouTubeSearchSuggestionsTests
{
    [Fact]
    public void Parse_ReadsTheSuggestions() =>
        Assert.Equal(
            ["kalafina", "kalafina magia", "калафіна"],
            YouTubeSearchSuggestions.Parse("""["kala",["kalafina","kalafina magia","калафіна"],[],{"google:suggestsubtypes":[[512],[512],[512]]}]"""));

    [Theory]
    [InlineData("")]
    [InlineData("<html>blocked</html>")]
    [InlineData("""{"error":"x"}""")]
    [InlineData("""["kala"]""")]
    public void Parse_IgnoresAnythingElse(string answer) => Assert.Empty(YouTubeSearchSuggestions.Parse(answer));
}
