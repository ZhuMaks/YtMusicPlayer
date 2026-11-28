using System.Net.Http.Headers;
using System.Text.Json;
using YtMusicPlayer.Core.Updates;

namespace YtMusicPlayer.YouTube.Updates;

/// <summary>
/// The newest release of the app's GitHub repository (api.github.com, no sign-in needed:
/// 60 requests an hour per address, the app asks at most once a day).
/// </summary>
public sealed class GitHubReleaseSource : IReleaseSource
{
    private readonly HttpClient _http;
    private readonly Uri _latestUrl;

    /// <param name="http">HTTP client.</param>
    /// <param name="repository">"owner/name".</param>
    public GitHubReleaseSource(HttpClient http, string repository)
    {
        _http = http;
        _latestUrl = new Uri($"https://api.github.com/repos/{repository}/releases/latest");
    }

    public async Task<AppRelease?> GetLatestAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _latestUrl);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("YtMusicPlayer", "1.0")); // required by GitHub
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null; // nothing published yet
        }

        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        return Parse(document.RootElement);
    }

    // JsonDocument rather than typed classes: nothing for trimming to break, and only four fields are read.
    /// <summary>Reads one release of the GitHub API; null for a draft or a tag that is not a version.</summary>
    public static AppRelease? Parse(JsonElement release)
    {
        if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True)
        {
            return null;
        }

        var version = UpdateChecker.ParseTag(release.TryGetProperty("tag_name", out var tag) ? tag.GetString() : null);
        if (version is null
            || !release.TryGetProperty("html_url", out var page)
            || !Uri.TryCreate(page.GetString(), UriKind.Absolute, out var pageUrl))
        {
            return null;
        }

        var assets = new List<ReleaseAsset>();
        if (release.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in list.EnumerateArray())
            {
                if (asset.TryGetProperty("name", out var name) && name.GetString() is { } fileName
                    && asset.TryGetProperty("browser_download_url", out var url)
                    && Uri.TryCreate(url.GetString(), UriKind.Absolute, out var downloadUrl))
                {
                    assets.Add(new ReleaseAsset(fileName, downloadUrl));
                }
            }
        }

        return new AppRelease(version, pageUrl, assets);
    }
}
