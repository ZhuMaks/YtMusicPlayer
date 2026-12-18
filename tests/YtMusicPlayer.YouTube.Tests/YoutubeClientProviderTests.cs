using System.Net;
using YoutubeExplode;

namespace YtMusicPlayer.YouTube.Tests;

public sealed class YoutubeClientProviderTests
{
    private static HttpRequestException Forbidden() =>
        new("Response status code does not indicate success: 403 (Forbidden).", null, HttpStatusCode.Forbidden);

    [Fact]
    public async Task ARejectedVisitor_IsReplaced_AndTheCallSucceeds()
    {
        var created = 0;
        var provider = new YoutubeClientProvider(() => { created++; return new YoutubeClient(); });
        var first = provider.Current;
        var calls = new List<YoutubeClient>();

        var result = await provider.RunAsync(client =>
        {
            calls.Add(client);
            return calls.Count == 1 ? throw Forbidden() : Task.FromResult("ok");
        });

        Assert.Equal("ok", result);
        Assert.Equal(2, created);
        Assert.Same(first, calls[0]);
        Assert.NotSame(first, calls[1]);
        Assert.Same(calls[1], provider.Current);
    }

    [Fact]
    public async Task AfterMaxVisitors_TheErrorIsReported()
    {
        var provider = new YoutubeClientProvider(() => new YoutubeClient());
        var calls = 0;

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            provider.RunAsync<string>(_ => { calls++; throw Forbidden(); }));

        Assert.Equal(YoutubeClientProvider.MaxVisitors, calls);
    }

    [Fact]
    public async Task OtherErrors_AreNotRetried()
    {
        var provider = new YoutubeClientProvider(() => new YoutubeClient());
        var calls = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provider.RunAsync<string>(_ => { calls++; throw new InvalidOperationException("no audio"); }));

        Assert.Equal(1, calls);
    }

    [Fact]
    public void OnlyARejectedVisitor_CountsAsRejection()
    {
        Assert.True(YoutubeClientProvider.IsVisitorRejection(Forbidden()));
        Assert.False(YoutubeClientProvider.IsVisitorRejection(new HttpRequestException("x", null, HttpStatusCode.NotFound)));
        Assert.False(YoutubeClientProvider.IsVisitorRejection(new InvalidOperationException()));
    }

    [Fact]
    public void Renew_KeepsAClientAnotherCallAlreadyReplaced()
    {
        var provider = new YoutubeClientProvider(() => new YoutubeClient());
        var old = provider.Current;
        provider.Renew(old);
        var fresh = provider.Current;

        provider.Renew(old);

        Assert.Same(fresh, provider.Current);
    }
}
