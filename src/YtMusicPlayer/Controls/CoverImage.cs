namespace YtMusicPlayer.Controls;

/// <summary>Makes the ImageSource of a cover picture from the web.</summary>
/// <remarks>
/// Always a new object (one ImageSource object can be shown by only one Image at a time).
/// On Windows without MAUI's own file cache: it keeps each picture in one file named after the
/// address, and when two cards showed the same cover (Daily mix, Your top and On repeat often start
/// with the same track) both loaded it at the same moment, one of them failed to write the shared
/// file and its cover stayed empty. WinUI's image loader keeps downloaded pictures in the system's
/// own web cache anyway. On Android pictures go through Glide, which has its own cache.
/// </remarks>
public static class CoverImage
{
    private static readonly bool s_useMauiCache = DeviceInfo.Platform != DevicePlatform.WinUI;

    /// <summary>
    /// A cover address that can be shown here: a saved picture that is not on this device (it was
    /// saved on another one, or the download was removed) becomes YouTube's preview of the video,
    /// whose id is the file's name.
    /// </summary>
    public static string? Usable(string? url)
    {
        if (url is null || url.StartsWith("http", StringComparison.OrdinalIgnoreCase) || File.Exists(url))
        {
            return url;
        }

        var name = Path.GetFileNameWithoutExtension(url.Replace('\\', '/').Split('/')[^1]);
        return name.Length == 11 ? "https://i.ytimg.com/vi/" + name + "/mqdefault.jpg" : null;
    }

    public static ImageSource FromUri(Uri uri) =>
        new UriImageSource { Uri = uri, CachingEnabled = s_useMauiCache, CacheValidity = TimeSpan.FromDays(7) };
}
