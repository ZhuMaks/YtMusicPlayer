using System.Net;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.YouTube.Playback;
using YtMusicPlayer.YouTube.Tests.Fakes;

namespace YtMusicPlayer.YouTube.Tests;

public class PlaybackDataTests
{
    [Theory]
    [InlineData("""..."audioConfig":{"loudnessDb":5.3600006,"perceptualLoudnessDb":-8.6},...""", 5.3600006)]
    [InlineData("""{"loudnessDb":-2}""", -2.0)]
    public void Loudness_IsReadFromThePlayerData(string page, double expected) =>
        Assert.Equal(expected, YouTubeLoudnessService.Parse(page));

    [Fact]
    public void Loudness_MissingFromThePage_IsNull() =>
        Assert.Null(YouTubeLoudnessService.Parse("<html>no player data</html>"));

    [Fact]
    public async Task Loudness_IsFetchedOnce_ThenRemembered()
    {
        var handler = new FakeHttpHandler((_, _) => (HttpStatusCode.OK, """<script>var x = {"loudnessDb":3.5};</script>"""));
        var service = new YouTubeLoudnessService(new HttpClient(handler), cacheFile: null);

        Assert.Equal(3.5, await service.GetLoudnessDbAsync("abc"));
        Assert.Equal(3.5, await service.GetLoudnessDbAsync("abc"));

        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://www.youtube.com/watch?v=abc", request.Request.RequestUri!.ToString());
    }

    [Fact]
    public void SponsorBlock_KeepsOnlyThisVideosSegments_InOrder()
    {
        const string Json = """
            [
              {"videoID":"other","segments":[{"segment":[1,2],"category":"music_offtopic"}]},
              {"videoID":"mine","segments":[
                {"segment":[200.5,230],"category":"music_offtopic"},
                {"segment":[0,12.25],"category":"music_offtopic"},
                {"segment":[50,40],"category":"music_offtopic"}
              ]}
            ]
            """;

        var segments = SponsorBlockService.Parse(Json, "mine");

        Assert.Equal(
            [new SkipSegment(TimeSpan.Zero, TimeSpan.FromSeconds(12.25)), new SkipSegment(TimeSpan.FromSeconds(200.5), TimeSpan.FromSeconds(230))],
            segments);
    }

    [Fact]
    public async Task SponsorBlock_AsksByHashPrefix_AndTreats404AsNothingMarked()
    {
        var handler = new FakeHttpHandler((_, _) => (HttpStatusCode.NotFound, "Not Found"));
        var service = new SponsorBlockService(new HttpClient(handler));

        Assert.Empty(await service.GetSegmentsAsync("dQw4w9WgXcQ"));

        var url = handler.Requests.Single().Request.RequestUri!.ToString();
        Assert.StartsWith("https://sponsor.ajay.app/api/skipSegments/", url, StringComparison.Ordinal);
        Assert.DoesNotContain("dQw4w9WgXcQ", url, StringComparison.Ordinal); // the server never learns the video
    }
}
