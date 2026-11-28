using System.Net;
using System.Text.Json;
using YtMusicPlayer.YouTube.Tests.Fakes;
using YtMusicPlayer.YouTube.Updates;

namespace YtMusicPlayer.YouTube.Tests;

public sealed class GitHubReleaseSourceTests
{
    private const string Release = """
        {
          "tag_name": "v1.2.0",
          "html_url": "https://github.com/ZhuMaks/YtMusicPlayer/releases/tag/v1.2.0",
          "draft": false,
          "assets": [
            { "name": "YtMusicPlayer-1.2.0.apk", "browser_download_url": "https://github.com/x/app.apk" },
            { "name": "broken" }
          ]
        }
        """;

    [Fact]
    public void Parse_ReadsVersionPageAndFiles()
    {
        using var json = JsonDocument.Parse(Release);

        var release = GitHubReleaseSource.Parse(json.RootElement);

        Assert.NotNull(release);
        Assert.Equal(new Version(1, 2, 0), release.Version);
        Assert.Equal("https://github.com/ZhuMaks/YtMusicPlayer/releases/tag/v1.2.0", release.PageUrl.AbsoluteUri);
        var asset = Assert.Single(release.Assets);
        Assert.Equal("YtMusicPlayer-1.2.0.apk", asset.Name);
    }

    [Fact]
    public void Parse_SkipsADraft()
    {
        using var json = JsonDocument.Parse("""{ "tag_name": "v9.0.0", "html_url": "https://x", "draft": true }""");

        Assert.Null(GitHubReleaseSource.Parse(json.RootElement));
    }

    [Fact]
    public async Task GetLatest_AsksGitHubWithAUserAgent()
    {
        using var handler = new FakeHttpHandler((_, _) => (HttpStatusCode.OK, Release));
        using var http = new HttpClient(handler);

        var release = await new GitHubReleaseSource(http, "ZhuMaks/YtMusicPlayer").GetLatestAsync();

        Assert.Equal(new Version(1, 2, 0), release?.Version);
        var request = Assert.Single(handler.Requests).Request;
        Assert.Equal("https://api.github.com/repos/ZhuMaks/YtMusicPlayer/releases/latest", request.RequestUri!.AbsoluteUri);
        Assert.NotEmpty(request.Headers.UserAgent);
    }

    [Fact]
    public async Task GetLatest_NothingPublishedYet_IsNull()
    {
        using var handler = new FakeHttpHandler((_, _) => (HttpStatusCode.NotFound, """{"message":"Not Found"}"""));
        using var http = new HttpClient(handler);

        Assert.Null(await new GitHubReleaseSource(http, "ZhuMaks/YtMusicPlayer").GetLatestAsync());
    }
}
