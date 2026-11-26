using YtMusicPlayer.Localization;
using YtMusicPlayer.Resources.Strings;

namespace YtMusicPlayer.Converters;

/// <summary>Formats a size the way people read it: 312 MB, 1.4 GB (units in the UI language).</summary>
public static class SizeFormatter
{
    private const double Megabyte = 1024 * 1024;
    private const double Gigabyte = Megabyte * 1024;

    public static string Format(long bytes) => bytes >= Gigabyte
        ? Loc.Format(AppResources.Size_GbFormat, bytes / Gigabyte)
        : Loc.Format(AppResources.Size_MbFormat, Math.Ceiling(bytes / Megabyte));
}
