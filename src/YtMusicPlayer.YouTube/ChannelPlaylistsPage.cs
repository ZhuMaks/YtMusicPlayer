using System.Text.Json;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube;

/// <summary>
/// Reads the playlists from the HTML of a channel's "Playlists" tab
/// (youtube.com/channel/ID/playlists): the page carries its data as JSON in "ytInitialData".
/// </summary>
/// <remarks>
/// YouTube moves things around in that JSON from time to time, so instead of following one exact
/// path the whole tree is walked, and every playlist card found is taken: the older
/// "gridPlaylistRenderer" and the newer "lockupViewModel". If nothing is recognised the result is
/// simply empty and the caller falls back to search.
/// </remarks>
public static class ChannelPlaylistsPage
{
    private const string DataStart = "ytInitialData = ";
    private const string LockupPlaylist = "LOCKUP_CONTENT_TYPE_PLAYLIST";

    public static IReadOnlyList<PlaylistInfo> Parse(string html, string channelTitle)
    {
        ArgumentNullException.ThrowIfNull(html);

        var start = html.IndexOf(DataStart, StringComparison.Ordinal);
        if (start < 0)
        {
            return [];
        }

        start += DataStart.Length;
        var end = html.IndexOf(";</script>", start, StringComparison.Ordinal);
        if (end < 0)
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(html.AsMemory(start, end - start));
            var playlists = new List<PlaylistInfo>();
            Walk(document.RootElement, channelTitle, playlists);
            return playlists.DistinctBy(p => p.Id, StringComparer.Ordinal).ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static void Walk(JsonElement element, string channelTitle, List<PlaylistInfo> found)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("gridPlaylistRenderer", out var grid) && FromGrid(grid, channelTitle) is { } fromGrid)
                {
                    found.Add(fromGrid);
                    return;
                }

                if (element.TryGetProperty("lockupViewModel", out var lockup) && FromLockup(lockup, channelTitle) is { } fromLockup)
                {
                    found.Add(fromLockup);
                    return;
                }

                foreach (var property in element.EnumerateObject())
                {
                    Walk(property.Value, channelTitle, found);
                }

                break;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    Walk(item, channelTitle, found);
                }

                break;
        }
    }

    // { "playlistId": "PL..", "title": { "runs": [ { "text": ".." } ] }, "thumbnail": { "thumbnails": [ { "url": ".." } ] } }
    private static PlaylistInfo? FromGrid(JsonElement grid, string channelTitle)
    {
        var id = StringValue(grid, "playlistId");
        var title = Text(Property(grid, "title"));
        if (id is null || title is null)
        {
            return null;
        }

        var thumbnail = Property(Property(grid, "thumbnail"), "thumbnails") is { ValueKind: JsonValueKind.Array } list && list.GetArrayLength() > 0
            ? StringValue(list[list.GetArrayLength() - 1], "url")
            : null;
        return new PlaylistInfo(id, title, null, AbsoluteUrl(thumbnail), PlaylistSource.Community, channelTitle);
    }

    // { "contentId": "PL..", "contentType": "LOCKUP_CONTENT_TYPE_PLAYLIST",
    //   "metadata": { "lockupMetadataViewModel": { "title": { "content": ".." } } },
    //   "contentImage": { ... "image": { "sources": [ { "url": ".." } ] } } }
    private static PlaylistInfo? FromLockup(JsonElement lockup, string channelTitle)
    {
        if (StringValue(lockup, "contentType") != LockupPlaylist || StringValue(lockup, "contentId") is not { } id)
        {
            return null;
        }

        var title = StringValue(Property(Property(Property(lockup, "metadata"), "lockupMetadataViewModel"), "title"), "content");
        if (title is null)
        {
            return null;
        }

        return new PlaylistInfo(id, title, null, AbsoluteUrl(FirstImageUrl(Property(lockup, "contentImage"))), PlaylistSource.Community, channelTitle);
    }

    // The first "sources": [ { "url": .. } ] anywhere below (the cover is nested a few levels deep).
    private static string? FirstImageUrl(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("sources", out var sources) && sources.ValueKind == JsonValueKind.Array && sources.GetArrayLength() > 0)
                {
                    return StringValue(sources[sources.GetArrayLength() - 1], "url");
                }

                foreach (var property in element.EnumerateObject())
                {
                    if (FirstImageUrl(property.Value) is { } url)
                    {
                        return url;
                    }
                }

                return null;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    if (FirstImageUrl(item) is { } url)
                    {
                        return url;
                    }
                }

                return null;

            default:
                return null;
        }
    }

    // "simpleText": ".." or "runs": [ { "text": ".." }, ... ]
    private static string? Text(JsonElement element)
    {
        if (StringValue(element, "simpleText") is { } simple)
        {
            return simple;
        }

        return Property(element, "runs") is { ValueKind: JsonValueKind.Array } runs
            ? string.Concat(runs.EnumerateArray().Select(r => StringValue(r, "text")))
            : null;
    }

    private static JsonElement Property(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

    private static string? StringValue(JsonElement element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static string? AbsoluteUrl(string? url) =>
        url is not null && url.StartsWith("//", StringComparison.Ordinal) ? "https:" + url : url;
}
