using System.Net;
using YtMusicPlayer.YouTube.Api;
using YtMusicPlayer.YouTube.Tests.Fakes;

namespace YtMusicPlayer.YouTube.Tests;

public sealed class YouTubeViewCountBatchTests : IDisposable
{
    private readonly FakeHttpHandler _handler = new((_, _) => (HttpStatusCode.OK, """
        {"items":[
          {"id":"a","statistics":{"viewCount":"2500000000","likeCount":"1"}},
          {"id":"b","statistics":{"viewCount":"17"}},
          {"id":"hidden","statistics":{}}
        ]}
        """));

    private readonly HttpClient _http;
    private readonly YouTubeViewCountBatch _batch;

    public YouTubeViewCountBatchTests()
    {
        _http = new HttpClient(_handler, disposeHandler: false);
        _batch = new YouTubeViewCountBatch(_http, new FakeAuthService());
    }

    public void Dispose()
    {
        _http.Dispose();
        _handler.Dispose();
    }

    [Fact]
    public async Task ManyVideos_OneRequest_WithTheirIdsAndToken()
    {
        var counts = await _batch.GetAsync(["a", "b", "hidden", "deleted"]);

        Assert.Equal(new Dictionary<string, long> { ["a"] = 2_500_000_000, ["b"] = 17 }, counts);
        var request = Assert.Single(_handler.Requests).Request;
        Assert.Contains("part=statistics", request.RequestUri!.Query, StringComparison.Ordinal);
        Assert.Contains("id=a,b,hidden,deleted", request.RequestUri.Query, StringComparison.Ordinal);
        Assert.Equal(FakeAuthService.Token, request.Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task MoreIdsThanOneRequestTakes_IsRefused() =>
        await Assert.ThrowsAsync<ArgumentException>(() => _batch.GetAsync(Enumerable.Range(0, 51).Select(i => $"v{i}").ToList()));
}
