using System.Net;
using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.YouTube.Tests;

public class LoopbackRedirectListenerTests
{
    [Fact]
    public void ParseQuery_DecodesValues()
    {
        var query = LoopbackRedirectListener.ParseQuery("/?code=4%2F0Ab&state=x+y&scope=a%20b&flag");

        Assert.Equal("4/0Ab", query["code"]);
        Assert.Equal("x y", query["state"]);
        Assert.Equal("a b", query["scope"]);
        Assert.Equal(string.Empty, query["flag"]);
    }

    [Fact]
    public void ParseQuery_NoQuery_ReturnsEmpty()
    {
        Assert.Empty(LoopbackRedirectListener.ParseQuery("/favicon.ico"));
    }

    [Fact]
    public async Task WaitForCallback_ReturnsParametersOfRedirect_AndIgnoresOtherRequests()
    {
        using var listener = new LoopbackRedirectListener();
        using var browser = new HttpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        var callback = listener.WaitForCallbackAsync(timeout.Token);

        // A browser may ask for the favicon first: that must not end the wait.
        using var favicon = await browser.GetAsync(new Uri(listener.RedirectUri, "favicon.ico"), timeout.Token);
        Assert.Equal(HttpStatusCode.NotFound, favicon.StatusCode);

        using var redirect = await browser.GetAsync(new Uri(listener.RedirectUri, "?code=abc&state=xyz"), timeout.Token);
        Assert.Equal(HttpStatusCode.OK, redirect.StatusCode);

        var query = await callback;
        Assert.Equal("abc", query["code"]);
        Assert.Equal("xyz", query["state"]);
    }

    [Fact]
    public void RedirectUri_IsLoopback()
    {
        using var listener = new LoopbackRedirectListener();

        Assert.Equal("127.0.0.1", listener.RedirectUri.Host);
        Assert.True(listener.RedirectUri.Port > 0);
    }
}
