using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace YtMusicPlayer.Controls;

/// <summary>How big a cover is shown, which decides the picture size asked from YouTube.</summary>
public enum ThumbnailQuality
{
    /// <summary>Rows and the player bar (about 56 px): the small preview is sharp enough and quickest.</summary>
    Small,

    /// <summary>Cards on shelves (about 150 px): the 480×360 preview.</summary>
    Medium,

    /// <summary>The big cover on Now playing: HD when the video has it.</summary>
    Large,
}

/// <summary>
/// Shows a YouTube cover in the size it is displayed at:
/// <c>&lt;Image controls:Thumbnail.Url="{Binding ThumbnailUrl}" controls:Thumbnail.Quality="Medium" /&gt;</c>.
/// </summary>
/// <remarks>
/// Tracks keep the small 320×180 preview address. Cut to a square that leaves 180×180 pixels, which
/// looked blurry on cards and very blurry on the big cover. Here the address is switched by size:
/// - Medium: the 480×360 preview. It has black bars above and below a 16:9 picture, so the image
///   is zoomed in a little inside its (clipping) frame until the bars are outside it.
/// - Large: 1280×720 (maxresdefault / hq720), checked once per video with a HEAD request and
///   remembered; until the answer comes, and for videos without HD, the Medium picture is shown.
/// Covers that are not YouTube video previews (saved files, playlist pictures) are shown as they are.
/// </remarks>
public static partial class Thumbnail
{
    // The 4:3 previews hold a 16:9 picture: zooming by 4/3 pushes the bars out of a square frame.
    private const double LetterboxZoom = 1.34;

    public static readonly BindableProperty UrlProperty =
        BindableProperty.CreateAttached("Url", typeof(string), typeof(Thumbnail), null, propertyChanged: OnChanged);

    public static readonly BindableProperty QualityProperty =
        BindableProperty.CreateAttached("Quality", typeof(ThumbnailQuality), typeof(Thumbnail), ThumbnailQuality.Medium, propertyChanged: OnChanged);

    private static readonly ConcurrentDictionary<string, Task<string?>> s_large = new(StringComparer.Ordinal);
    private static readonly HttpClient s_http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(15) })
    {
        Timeout = TimeSpan.FromSeconds(8),
    };

    public static string? GetUrl(BindableObject view) => (string?)view.GetValue(UrlProperty);

    public static void SetUrl(BindableObject view, string? value) => view.SetValue(UrlProperty, value);

    public static ThumbnailQuality GetQuality(BindableObject view) => (ThumbnailQuality)view.GetValue(QualityProperty);

    public static void SetQuality(BindableObject view, ThumbnailQuality value) => view.SetValue(QualityProperty, value);

    /// <summary>The video id of a YouTube preview address (i.ytimg.com/vi/ID/...), or null.</summary>
    public static string? VideoIdOf(string? url) =>
        url is not null && PreviewPattern().Match(url) is { Success: true } match ? match.Groups["id"].Value : null;

    private static void OnChanged(BindableObject bindable, object? oldValue, object? newValue)
    {
        if (bindable is Image image)
        {
            Apply(image);
        }
    }

    private static void Apply(Image image)
    {
        var url = GetUrl(image);
        var id = VideoIdOf(url);
        if (id is null)
        {
            Show(image, url, zoom: 1);
            return;
        }

        switch (GetQuality(image))
        {
            case ThumbnailQuality.Small:
                Show(image, $"https://i.ytimg.com/vi/{id}/mqdefault.jpg", zoom: 1);
                break;
            case ThumbnailQuality.Large:
                var large = s_large.GetOrAdd(id, FindLargeAsync);
                if (large.IsCompletedSuccessfully && large.Result is { } hd)
                {
                    Show(image, hd, zoom: 1);
                    break;
                }

                ShowMedium(image, id);
                if (!large.IsCompleted)
                {
                    _ = ShowLargeWhenFoundAsync(image, url!, large);
                }

                break;
            default:
                ShowMedium(image, id);
                break;
        }
    }

    private static void ShowMedium(Image image, string id) => Show(image, $"https://i.ytimg.com/vi/{id}/hqdefault.jpg", LetterboxZoom);

    private static void Show(Image image, string? url, double zoom)
    {
        image.Scale = zoom;
        image.Source = url is not null && Uri.TryCreate(url, UriKind.Absolute, out var uri)
            ? uri.IsFile ? ImageSource.FromFile(uri.LocalPath) : new UriImageSource { Uri = uri, CachingEnabled = true, CacheValidity = TimeSpan.FromDays(7) }
            : url is not null ? ImageSource.FromFile(url) : null;
    }

    private static async Task ShowLargeWhenFoundAsync(Image image, string url, Task<string?> large)
    {
        var hd = await large.ConfigureAwait(false);
        if (hd is null)
        {
            return;
        }

        image.Dispatcher.Dispatch(() =>
        {
            // The image may show another track by now.
            if (GetUrl(image) == url && GetQuality(image) == ThumbnailQuality.Large)
            {
                Show(image, hd, zoom: 1);
            }
        });
    }

    // HD previews exist only for videos uploaded in HD; a missing one answers 404.
    private static async Task<string?> FindLargeAsync(string id)
    {
        foreach (var name in new[] { "maxresdefault.jpg", "hq720.jpg" })
        {
            var url = $"https://i.ytimg.com/vi/{id}/{name}";
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Head, url);
                using var response = await s_http.SendAsync(request).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    return url;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                // Offline or slow: show the medium picture, and try again next time.
                s_large.TryRemove(id, out _);
                return null;
            }
        }

        return null;
    }

    [GeneratedRegex(@"^https?://i\d?\.ytimg\.com/vi(?:_webp)?/(?<id>[A-Za-z0-9_-]{11})/(?:mq|hq|sd|maxres)?default\.jpg", RegexOptions.CultureInvariant)]
    private static partial Regex PreviewPattern();
}
