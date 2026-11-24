using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Xml;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Metadata;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube.Api;

/// <summary>
/// Reads the signed-in user's playlists through the official YouTube Data API v3.
/// </summary>
/// <remarks>
/// Every request costs quota (10,000 units per day for free; a list request costs 1 unit and
/// returns up to 50 items), so requests are batched by 50.
/// </remarks>
public sealed class YouTubePlaylistProvider : IPlaylistProvider
{
    /// <summary>Special id of the user's "Liked videos" playlist.</summary>
    public const string LikedVideosPlaylistId = "LL";

    private const int PageSize = 50;
    private static readonly Uri s_apiBase = new("https://www.googleapis.com/youtube/v3/");

    private readonly HttpClient _http;
    private readonly IAuthService _auth;

    public YouTubePlaylistProvider(HttpClient http, IAuthService auth)
    {
        _http = http;
        _auth = auth;
    }

    public async Task<IReadOnlyList<PlaylistInfo>> GetPlaylistsAsync(CancellationToken cancellationToken = default)
    {
        // "Liked videos" is not returned by playlists?mine=true, but it is readable by its id.
        var result = new List<PlaylistInfo> { new(LikedVideosPlaylistId, "Liked videos", TrackCount: null) };

        string? pageToken = null;
        do
        {
            var page = await GetAsync(
                $"playlists?part=snippet,contentDetails&mine=true&maxResults={PageSize}{PageTokenParameter(pageToken)}",
                GoogleJsonContext.Default.PlaylistListResponse,
                cancellationToken).ConfigureAwait(false);

            foreach (var item in page.Items ?? [])
            {
                if (item.Id is null)
                {
                    continue;
                }

                result.Add(new PlaylistInfo(
                    item.Id,
                    item.Snippet?.Title ?? item.Id,
                    item.ContentDetails?.ItemCount,
                    BestThumbnail(item.Snippet?.Thumbnails)));
            }

            pageToken = page.NextPageToken;
        }
        while (pageToken is not null);

        return result;
    }

    public async Task<IReadOnlyList<Track>> GetTracksAsync(string playlistId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playlistId);

        // 1) The playlist itself only gives video ids, in playlist order.
        var videoIds = new List<string>();
        string? pageToken = null;
        do
        {
            var page = await GetAsync(
                $"playlistItems?part=contentDetails&playlistId={Uri.EscapeDataString(playlistId)}&maxResults={PageSize}{PageTokenParameter(pageToken)}",
                GoogleJsonContext.Default.PlaylistItemListResponse,
                cancellationToken).ConfigureAwait(false);

            videoIds.AddRange((page.Items ?? []).Select(i => i.ContentDetails?.VideoId).OfType<string>());
            pageToken = page.NextPageToken;
        }
        while (pageToken is not null);

        // 2) Titles, channels and durations come from videos.list, 50 ids per request.
        var tracksById = new Dictionary<string, Track>(StringComparer.Ordinal);
        foreach (var chunk in videoIds.Distinct(StringComparer.Ordinal).Chunk(PageSize))
        {
            var page = await GetAsync(
                $"videos?part=snippet,contentDetails&id={string.Join(',', chunk.Select(Uri.EscapeDataString))}&maxResults={PageSize}",
                GoogleJsonContext.Default.VideoListResponse,
                cancellationToken).ConfigureAwait(false);

            foreach (var video in page.Items ?? [])
            {
                if (ToTrack(video) is { } track)
                {
                    tracksById[track.Id] = track;
                }
            }
        }

        // Deleted and private videos are not returned by videos.list, so they are skipped here.
        return videoIds.Where(tracksById.ContainsKey).Select(id => tracksById[id]).ToList();
    }

    private static Track? ToTrack(VideoResource video)
    {
        if (video.Id is null || video.Snippet?.Title is null)
        {
            return null;
        }

        // Live streams and premieres can't be played as normal tracks.
        if (video.Snippet.LiveBroadcastContent is "live" or "upcoming")
        {
            return null;
        }

        var (artist, title) = TrackTitleParser.Parse(video.Snippet.Title, video.Snippet.ChannelTitle ?? string.Empty);
        return new Track(video.Id, title, artist, ParseDuration(video.ContentDetails?.Duration), BestThumbnail(video.Snippet.Thumbnails));
    }

    // XmlConvert understands ISO 8601 durations ("PT1H2M3S"), the format YouTube uses.
    private static TimeSpan ParseDuration(string? iso8601)
    {
        if (string.IsNullOrEmpty(iso8601))
        {
            return TimeSpan.Zero;
        }

        try
        {
            return XmlConvert.ToTimeSpan(iso8601);
        }
        catch (FormatException)
        {
            return TimeSpan.Zero;
        }
    }

    // "medium" (320x180) is a clean 16:9 frame; "high" and "default" are 4:3 with black bars.
    private static string? BestThumbnail(ThumbnailSet? set) =>
        set?.Medium?.Url ?? set?.Maxres?.Url ?? set?.High?.Url ?? set?.Standard?.Url ?? set?.Default?.Url;

    private static string PageTokenParameter(string? pageToken) =>
        pageToken is null ? string.Empty : $"&pageToken={Uri.EscapeDataString(pageToken)}";

    private async Task<T> GetAsync<T>(string relativeUrl, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        var accessToken = await _auth.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(s_apiBase, relativeUrl));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await CreateErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        return await response.Content.ReadFromJsonAsync(typeInfo, cancellationToken).ConfigureAwait(false)
            ?? throw new YouTubeApiException("YouTube returned an empty response.");
    }

    private static async Task<YouTubeApiException> CreateErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        GoogleError? error = null;
        try
        {
            var body = await response.Content
                .ReadFromJsonAsync(GoogleJsonContext.Default.GoogleErrorResponse, cancellationToken)
                .ConfigureAwait(false);
            error = body?.Error;
        }
        catch (JsonException)
        {
            // Not a JSON error body; fall back to the status code below.
        }

        var reason = error?.Errors is [var first, ..] ? first.Reason : null;
        var message = reason switch
        {
            "quotaExceeded" => "The daily YouTube API quota is used up. Try again tomorrow.",
            "accessNotConfigured" => "YouTube Data API v3 is not enabled in your Google Cloud project.",
            "playlistNotFound" => "The playlist was not found or is private.",
            _ => error?.Message ?? $"YouTube API request failed ({(int)response.StatusCode}).",
        };

        return new YouTubeApiException(response.StatusCode, reason, message);
    }
}
