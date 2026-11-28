using System.Globalization;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.Services;

namespace YtMusicPlayer.Converters;

/// <summary>
/// The second line of a track row: "Artist · 1.2B views" once the count is known, else the artist.
/// Values: the artist, the track id, and <see cref="ViewCounts.Version"/> (only to be asked again
/// when new counts arrive).
/// </summary>
public sealed class ArtistWithViewsConverter : IMultiValueConverter
{
    private static ViewCounts? s_counts;

    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        var artist = values.Length > 0 ? values[0] as string ?? string.Empty : string.Empty;
        if (values.Length < 2 || values[1] is not string id || id.Length == 0)
        {
            return artist;
        }

        s_counts ??= Application.Current?.Resources.TryGetValue("ViewCounts", out var counts) == true ? counts as ViewCounts : null;
        return s_counts?.Get(id) is { } views ? $"{artist} · {Format(views)}" : artist;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    public static string Format(long views) => views >= 10_000
        ? Loc.Format(AppResources.Stats_ViewsShortCompactFormat, CountFormatter.Compact(views))
        : Plural.Format(views, AppResources.Stats_ViewsShortOneFormat, AppResources.Stats_ViewsShortFewFormat, AppResources.Stats_ViewsShortManyFormat);
}
