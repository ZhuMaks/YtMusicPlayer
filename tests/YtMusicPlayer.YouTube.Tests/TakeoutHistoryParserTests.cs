using System.Text;
using YtMusicPlayer.YouTube.Takeout;

namespace YtMusicPlayer.YouTube.Tests;

public class TakeoutHistoryParserTests
{
    private const string Sample = """
        [
          {"header":"YouTube Music","title":"Watched Believer","titleUrl":"https://music.youtube.com/watch?v=7wtfhZwyrcc",
           "subtitles":[{"name":"Imagine Dragons - Topic"}],"time":"2024-03-01T18:20:00.123Z","products":["YouTube"]},
          {"header":"YouTube","title":"Переглянуто: Ariabl'eyeS - Reincarnation (Official Video)","titleUrl":"https://www.youtube.com/watch?v=abcdefghijk",
           "subtitles":[{"name":"Ariabl'eyeS"}],"time":"2024-03-02T10:00:00Z"},
          {"header":"YouTube","title":"Watched How to fix a bike","titleUrl":"https://www.youtube.com/watch?v=bike1234567",
           "subtitles":[{"name":"Bike Channel"}],"time":"2024-03-03T10:00:00Z"},
          {"header":"YouTube","title":"Watched Some ad","titleUrl":"https://www.youtube.com/watch?v=adadadadada",
           "time":"2024-03-04T10:00:00Z","details":[{"name":"From Google Ads"}]},
          {"header":"YouTube","title":"Watched a video that has been removed","time":"2024-03-05T10:00:00Z"}
        ]
        """;

    [Fact]
    public async Task Parse_KeepsMusicOnly()
    {
        var history = await TakeoutHistoryParser.ParseAsync(ToStream(Sample));

        Assert.Equal(5, history.TotalEntries);
        Assert.Equal(["7wtfhZwyrcc", "abcdefghijk"], history.Plays.Select(p => p.Track.Id));
    }

    [Fact]
    public async Task Parse_CleansTitles_AndKeepsTime()
    {
        var history = await TakeoutHistoryParser.ParseAsync(ToStream(Sample));

        var music = history.Plays[0];
        Assert.Equal(("Imagine Dragons", "Believer"), (music.Track.Artist, music.Track.Title));
        Assert.Equal(new DateTimeOffset(2024, 3, 1, 18, 20, 0, 123, TimeSpan.Zero), music.PlayedAt);

        var video = history.Plays[1];
        Assert.Equal(("Ariabl'eyeS", "Reincarnation"), (video.Track.Artist, video.Track.Title));
    }

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://music.youtube.com/watch?v=dQw4w9WgXcQ&list=RD", "dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/channel/UC123", null)]
    [InlineData(null, null)]
    public void VideoIdFromUrl_HandlesUrlForms(string? url, string? expected)
    {
        Assert.Equal(expected, TakeoutHistoryParser.VideoIdFromUrl(url));
    }

    [Fact]
    public async Task Parse_HtmlFile_ThrowsFormatException()
    {
        await Assert.ThrowsAsync<FormatException>(() =>
            TakeoutHistoryParser.ParseAsync(ToStream("<html><body>history</body></html>")));
    }

    private static MemoryStream ToStream(string text) => new(Encoding.UTF8.GetBytes(text));
}
