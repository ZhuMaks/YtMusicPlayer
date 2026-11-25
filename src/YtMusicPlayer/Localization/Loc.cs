using System.Globalization;

namespace YtMusicPlayer.Localization;

/// <summary>Helpers for texts built in C#.</summary>
public static class Loc
{
    /// <summary>
    /// Fills a localized pattern ("...Format" resources): <c>Loc.Format(AppResources.Search_FoundFormat, count)</c>.
    /// The pattern comes from the UI language; numbers inside follow the regional format.
    /// </summary>
    public static string Format(string format, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, format, args);
}
