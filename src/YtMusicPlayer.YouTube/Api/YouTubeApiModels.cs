namespace YtMusicPlayer.YouTube.Api;

// DTOs for the YouTube Data API v3 (camelCase JSON). Only the fields the app uses are declared;
// System.Text.Json ignores the rest. Everything is nullable: the API omits fields freely.

internal sealed record PlaylistListResponse(string? NextPageToken, IReadOnlyList<PlaylistResource>? Items);

internal sealed record PlaylistResource(string? Id, PlaylistSnippet? Snippet, PlaylistContentDetails? ContentDetails);

internal sealed record PlaylistSnippet(string? Title, ThumbnailSet? Thumbnails);

internal sealed record PlaylistContentDetails(int? ItemCount);

internal sealed record PlaylistItemListResponse(string? NextPageToken, IReadOnlyList<PlaylistItemResource>? Items);

internal sealed record PlaylistItemResource(PlaylistItemContentDetails? ContentDetails);

internal sealed record PlaylistItemContentDetails(string? VideoId);

internal sealed record VideoListResponse(IReadOnlyList<VideoResource>? Items);

internal sealed record VideoResource(string? Id, VideoSnippet? Snippet, VideoContentDetails? ContentDetails);

internal sealed record VideoSnippet(string? Title, string? ChannelTitle, string? LiveBroadcastContent, ThumbnailSet? Thumbnails);

/// <param name="Duration">ISO 8601 duration, e.g. "PT3M51S".</param>
internal sealed record VideoContentDetails(string? Duration);

internal sealed record VideoStatisticsListResponse(IReadOnlyList<VideoStatisticsResource>? Items);

internal sealed record VideoStatisticsResource(string? Id, VideoStatistics? Statistics);

// The API sends the numbers as strings ("viewCount": "123456").
internal sealed record VideoStatistics(string? ViewCount);

internal sealed record ThumbnailSet(Thumbnail? Default, Thumbnail? Medium, Thumbnail? High, Thumbnail? Standard, Thumbnail? Maxres);

internal sealed record Thumbnail(string? Url);

internal sealed record GoogleErrorResponse(GoogleError? Error);

internal sealed record GoogleError(int Code, string? Message, IReadOnlyList<GoogleErrorDetail>? Errors);

internal sealed record GoogleErrorDetail(string? Reason);
