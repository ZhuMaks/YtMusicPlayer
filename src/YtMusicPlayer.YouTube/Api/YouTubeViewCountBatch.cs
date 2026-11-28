using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using YtMusicPlayer.Core.Abstractions;

namespace YtMusicPlayer.YouTube.Api;

/// <summary>
/// View counts through the official YouTube Data API v3 (videos.list, part=statistics):
/// 50 videos per request, 1 quota unit each. Needs the signed-in user (youtube.readonly).
/// </summary>
public sealed class YouTubeViewCountBatch : IViewCountBatch
{
    private static readonly Uri s_apiBase = new("https://www.googleapis.com/youtube/v3/");

    private readonly HttpClient _http;
    private readonly IAuthService _auth;

    public YouTubeViewCountBatch(HttpClient http, IAuthService auth)
    {
        _http = http;
        _auth = auth;
    }

    public int MaxIds => 50;

    public bool IsAvailable => _auth.IsSignedIn;

    public async Task<IReadOnlyDictionary<string, long>> GetAsync(IReadOnlyCollection<string> videoIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(videoIds);
        if (videoIds.Count == 0)
        {
            return new Dictionary<string, long>();
        }

        if (videoIds.Count > MaxIds)
        {
            throw new ArgumentException($"At most {MaxIds} ids per request.", nameof(videoIds));
        }

        var accessToken = await _auth.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
        var ids = string.Join(',', videoIds.Select(Uri.EscapeDataString));
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(s_apiBase, $"videos?part=statistics&id={ids}&maxResults={MaxIds}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new YouTubeApiException(response.StatusCode, reason: null, $"YouTube API request failed ({(int)response.StatusCode}).");
        }

        var page = await response.Content
            .ReadFromJsonAsync(GoogleJsonContext.Default.VideoStatisticsListResponse, cancellationToken)
            .ConfigureAwait(false);

        var counts = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var video in page?.Items ?? [])
        {
            if (video.Id is not null
                && long.TryParse(video.Statistics?.ViewCount, NumberStyles.None, CultureInfo.InvariantCulture, out var views))
            {
                counts[video.Id] = views;
            }
        }

        return counts;
    }
}
