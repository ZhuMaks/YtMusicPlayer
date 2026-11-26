using YtMusicPlayer.Localization;
using YtMusicPlayer.Resources.Strings;

namespace YtMusicPlayer.Converters;

/// <summary>Big numbers the way YouTube shows them: 1.2K, 3.4M, 1.2B (тис., млн, млрд in Ukrainian).</summary>
public static class CountFormatter
{
    public static string Compact(long value) => value switch
    {
        >= 1_000_000_000 => Loc.Format(AppResources.Count_BillionFormat, value / 1_000_000_000d),
        >= 1_000_000 => Loc.Format(AppResources.Count_MillionFormat, value / 1_000_000d),
        >= 10_000 => Loc.Format(AppResources.Count_ThousandFormat, value / 1_000d),
        _ => value.ToString("N0", System.Globalization.CultureInfo.CurrentCulture),
    };
}
