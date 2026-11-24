using System.Net;
using YtMusicPlayer.YouTube.Api;
using YtMusicPlayer.YouTube.Tests.Fakes;

namespace YtMusicPlayer.YouTube.Tests;

public sealed class YouTubePlaylistProviderTests : IDisposable
{
    private FakeHttpHandler _handler = new((_, _) => (HttpStatusCode.OK, "{}"));
    private HttpClient? _http;

    public void Dispose()
    {
        _http?.Dispose();
        _handler.Dispose();
    }

    [Fact]
    public async Task GetPlaylists_StartsWithLikedVideos_AndFollowsPages()
    {
        var provider = CreateProvider((request, _) => request.RequestUri!.Query.Contains("pageToken=P2", StringComparison.Ordinal)
            ? (HttpStatusCode.OK, """{"items":[{"id":"PL2","snippet":{"title":"Second"},"contentDetails":{"itemCount":3}}]}""")
            : (HttpStatusCode.OK, """{"nextPageToken":"P2","items":[{"id":"PL1","snippet":{"title":"First","thumbnails":{"medium":{"url":"https://img/1"},"high":{"url":"https://img/high"}}},"contentDetails":{"itemCount":10}}]}"""));

        var playlists = await provider.GetPlaylistsAsync();

        Assert.Equal(["LL", "PL1", "PL2"], playlists.Select(p => p.Id));
        Assert.Equal("First", playlists[1].Title);
        Assert.Equal(10, playlists[1].TrackCount);
        Assert.Equal("https://img/1", playlists[1].ThumbnailUrl);
        Assert.Equal(2, _handler.Requests.Count);
    }

    [Fact]
    public async Task GetTracks_KeepsPlaylistOrder_SkipsUnavailableAndLiveVideos()
    {
        var provider = CreateProvider((request, _) => request.RequestUri!.AbsolutePath.EndsWith("/playlistItems", StringComparison.Ordinal)
            ? (HttpStatusCode.OK, """{"items":[{"contentDetails":{"videoId":"b"}},{"contentDetails":{"videoId":"deleted"}},{"contentDetails":{"videoId":"a"}},{"contentDetails":{"videoId":"live"}}]}""")
            : (HttpStatusCode.OK, """
                {"items":[
                  {"id":"a","snippet":{"title":"Artist A - Song A (Official Video)","channelTitle":"ArtistAVEVO","liveBroadcastContent":"none"},"contentDetails":{"duration":"PT3M51S"}},
                  {"id":"b","snippet":{"title":"Song B","channelTitle":"Artist B - Topic","liveBroadcastContent":"none"},"contentDetails":{"duration":"PT1H2M3S"}},
                  {"id":"live","snippet":{"title":"Radio","channelTitle":"X","liveBroadcastContent":"live"},"contentDetails":{"duration":"P0D"}}
                ]}
                """));

        var tracks = await provider.GetTracksAsync("PL1");

        Assert.Equal(["b", "a"], tracks.Select(t => t.Id));
        Assert.Equal(("Artist B", "Song B"), (tracks[0].Artist, tracks[0].Title));
        Assert.Equal(new TimeSpan(1, 2, 3), tracks[0].Duration);
        Assert.Equal(TimeSpan.FromSeconds(231), tracks[1].Duration);
    }

    [Fact]
    public async Task Requests_SendBearerToken()
    {
        var provider = CreateProvider((_, _) => (HttpStatusCode.OK, """{"items":[]}"""));

        await provider.GetPlaylistsAsync();

        var authorization = _handler.Requests[0].Request.Headers.Authorization;
        Assert.Equal("Bearer", authorization?.Scheme);
        Assert.Equal(FakeAuthService.Token, authorization?.Parameter);
    }

    [Fact]
    public async Task QuotaExceeded_ThrowsYouTubeApiExceptionWithReason()
    {
        var provider = CreateProvider((_, _) => (HttpStatusCode.Forbidden,
            """{"error":{"code":403,"message":"quota","errors":[{"reason":"quotaExceeded"}]}}"""));

        var ex = await Assert.ThrowsAsync<YouTubeApiException>(() => provider.GetPlaylistsAsync());

        Assert.Equal("quotaExceeded", ex.Reason);
        Assert.Equal(HttpStatusCode.Forbidden, ex.StatusCode);
    }

    private YouTubePlaylistProvider CreateProvider(Func<HttpRequestMessage, string, (HttpStatusCode, string)> respond)
    {
        _handler.Dispose();
        _handler = new FakeHttpHandler(respond);
        _http = new HttpClient(_handler, disposeHandler: false);
        return new YouTubePlaylistProvider(_http, new FakeAuthService());
    }
}
