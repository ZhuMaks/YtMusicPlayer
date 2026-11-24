using System.Text;
using YtMusicPlayer.YouTube.Takeout;

namespace YtMusicPlayer.YouTube.Tests;

public class TakeoutHistoryParserTests
{
    [Fact]
    public async Task YouTubeMusic_AndTopicChannels_AreMusic()
    {
        var history = await ParseAsync(
            Entry("YouTube Music", "Watched Believer", "7wtfhZwyrcc", "Imagine Dragons"),
            Entry("YouTube", "Watched Thunder", "thunder0001", "Imagine Dragons - Topic"));

        Assert.Equal(["7wtfhZwyrcc", "thunder0001"], Ids(history));
        Assert.Equal(("Imagine Dragons", "Believer"), (history.Plays[0].Track.Artist, history.Plays[0].Track.Title));
    }

    [Fact]
    public async Task OrdinaryVideos_WithDashInTitle_AreNotMusic()
    {
        var history = await ParseAsync(
            Entry("YouTube", "Ви дивилися відео Шоу - Випуск 5", "show0000005", "Шоу Канал"),
            Entry("YouTube", "Watched How to fix a bike - part 2", "bike1234567", "Bike Channel"));

        Assert.Empty(history.Plays);
    }

    [Fact]
    public async Task StrongMarkers_MakeAVideoMusic_AndUkrainianPrefixIsRemoved()
    {
        var history = await ParseAsync(
            Entry("YouTube", "Ви дивилися відео Ariabl'eyeS - Reincarnation (Official Video)", "abcdefghijk", "Ariabl'eyeS"));

        var track = Assert.Single(history.Plays).Track;
        Assert.Equal(("Ariabl'eyeS", "Reincarnation"), (track.Artist, track.Title));
    }

    [Fact]
    public async Task VideosFromMusicChannels_AreMusic_EvenWithoutMarkers()
    {
        var history = await ParseAsync(
            Entry("YouTube Music", "Watched Song A", "songA000001", "Hades"),
            Entry("YouTube", "Watched In the Blood", "blood000001", "HADES"));

        Assert.Equal(["songA000001", "blood000001"], Ids(history));
    }

    [Fact]
    public async Task KnownArtistsFromTheApp_HelpRecogniseMusic()
    {
        var history = await TakeoutHistoryParser.ParseAsync(
            ToStream(Json(Entry("YouTube", "Watched 憑影リタニア", "litania0001", "Ariabl'eyeS"))),
            knownArtists: ["Ariabl'eyeS"]);

        Assert.Equal(["litania0001"], Ids(history));
    }

    [Fact]
    public async Task RepeatedArtistDashSongVideo_IsMusic_SingleWatchIsNot()
    {
        var history = await ParseAsync(
            Entry("YouTube", "Watched Band - Song", "repeated001", "Some Channel"),
            Entry("YouTube", "Watched Band - Song", "repeated001", "Some Channel"),
            Entry("YouTube", "Watched Band - Song", "repeated001", "Some Channel"),
            Entry("YouTube", "Watched Vlog - Day 1", "vlog0000001", "Vlogger"));

        Assert.Equal(3, history.Plays.Count);
        Assert.All(history.Plays, p => Assert.Equal("repeated001", p.Track.Id));
    }

    [Fact]
    public async Task AdsAndRemovedVideos_AreSkipped()
    {
        var json = """
            [
              {"header":"YouTube Music","title":"Watched Ad","titleUrl":"https://www.youtube.com/watch?v=adadadadada",
               "time":"2024-03-04T10:00:00Z","details":[{"name":"From Google Ads"}]},
              {"header":"YouTube Music","title":"Watched a video that has been removed","time":"2024-03-05T10:00:00Z"}
            ]
            """;

        var history = await TakeoutHistoryParser.ParseAsync(ToStream(json));

        Assert.Equal(2, history.TotalEntries);
        Assert.Empty(history.Plays);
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
    public async Task HtmlFile_ThrowsFormatException()
    {
        await Assert.ThrowsAsync<FormatException>(() =>
            TakeoutHistoryParser.ParseAsync(ToStream("<html><body>history</body></html>")));
    }

    private static Task<TakeoutHistory> ParseAsync(params string[] entries) =>
        TakeoutHistoryParser.ParseAsync(ToStream(Json(entries)));

    private static string Entry(string header, string title, string videoId, string channel) =>
        $$"""{"header":"{{header}}","title":"{{title}}","titleUrl":"https://www.youtube.com/watch?v={{videoId}}","subtitles":[{"name":"{{channel}}"}],"time":"2024-03-01T18:20:00Z"}""";

    private static string Json(params string[] entries) => "[" + string.Join(",", entries) + "]";

    private static string[] Ids(TakeoutHistory history) => history.Plays.Select(p => p.Track.Id).ToArray();

    private static MemoryStream ToStream(string text) => new(Encoding.UTF8.GetBytes(text));
}
