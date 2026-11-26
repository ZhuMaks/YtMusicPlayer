using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube.Tests;

public class ChannelPlaylistsPageTests
{
    private static string Page(string json) =>
        $"<html><script>var ytInitialData = {json};</script><script>other()</script></html>";

    [Fact]
    public void ReadsTheNewerLockupCards()
    {
        const string Json = """
            {"contents":{"tabs":[{"tabRenderer":{"title":"Playlists","content":{"richGridRenderer":{"contents":[
              {"richItemRenderer":{"content":{"lockupViewModel":{
                "contentId":"PLnightcore","contentType":"LOCKUP_CONTENT_TYPE_PLAYLIST",
                "contentImage":{"collectionThumbnailViewModel":{"primaryThumbnail":{"thumbnailViewModel":{"image":{"sources":[{"url":"https://i.ytimg.com/a.jpg"}]}}}}},
                "metadata":{"lockupMetadataViewModel":{"title":{"content":"♥ All Nightcore's ♥"}}}}}}},
              {"richItemRenderer":{"content":{"lockupViewModel":{
                "contentId":"video1","contentType":"LOCKUP_CONTENT_TYPE_VIDEO",
                "metadata":{"lockupMetadataViewModel":{"title":{"content":"A video"}}}}}}}
            ]}}}}]}}
            """;

        var playlists = ChannelPlaylistsPage.Parse(Page(Json), "Chino");

        var playlist = Assert.Single(playlists);
        Assert.Equal(new PlaylistInfo("PLnightcore", "♥ All Nightcore's ♥", null, "https://i.ytimg.com/a.jpg", PlaylistSource.Community, "Chino"), playlist);
    }

    [Fact]
    public void ReadsTheOlderGridCards_AndTakesEachPlaylistOnce()
    {
        const string Json = """
            {"items":[
              {"gridPlaylistRenderer":{"playlistId":"PL1","title":{"runs":[{"text":"Sad "},{"text":"songs"}]},
                "thumbnail":{"thumbnails":[{"url":"//i.ytimg.com/small.jpg"},{"url":"//i.ytimg.com/big.jpg"}]}}},
              {"gridPlaylistRenderer":{"playlistId":"PL1","title":{"simpleText":"Sad songs"}}},
              {"gridPlaylistRenderer":{"playlistId":"PL2","title":{"simpleText":"Covers"}}}
            ]}
            """;

        var playlists = ChannelPlaylistsPage.Parse(Page(Json), "Someone");

        Assert.Equal(["PL1", "PL2"], playlists.Select(p => p.Id));
        Assert.Equal("Sad songs", playlists[0].Title);
        Assert.Equal("https://i.ytimg.com/big.jpg", playlists[0].ThumbnailUrl);
    }

    [Theory]
    [InlineData("<html>no data here</html>")]
    [InlineData("<script>var ytInitialData = {broken;</script>")]
    public void APageWithoutUsableData_GivesNothing(string html) =>
        Assert.Empty(ChannelPlaylistsPage.Parse(html, "Someone"));
}
