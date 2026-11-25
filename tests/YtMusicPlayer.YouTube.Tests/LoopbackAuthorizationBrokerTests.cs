using YtMusicPlayer.YouTube.Auth;
using YtMusicPlayer.YouTube.Tests.Fakes;

namespace YtMusicPlayer.YouTube.Tests;

public class LoopbackAuthorizationBrokerTests
{
    [Fact]
    public async Task OpensThePageForItsRedirect_AndReturnsWhatGoogleSentThere()
    {
        var browser = new FakeBrowser();
        var broker = new LoopbackAuthorizationBroker(browser);
        Uri? redirect = null;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        var authorize = broker.AuthorizeAsync(
            r =>
            {
                redirect = r;
                return new Uri("https://accounts.google.com/o/oauth2/v2/auth?redirect_uri=" + Uri.EscapeDataString(r.ToString()));
            },
            timeout.Token);

        // What Google does after sign-in: the browser goes to the redirect address with the code.
        Assert.NotNull(browser.OpenedUri);
        using var http = new HttpClient();
        using var response = await http.GetAsync(new Uri(redirect!, "?code=abc&state=xyz"), timeout.Token);
        var result = await authorize;

        Assert.Equal(redirect, result.RedirectUri);
        Assert.Equal("abc", result.Parameters["code"]);
        Assert.Equal("xyz", result.Parameters["state"]);
    }
}
