using System.Globalization;

namespace YtMusicPlayer.Localization;

/// <summary>
/// Formats a bound value with a localized pattern: ConverterParameter is the resource key.
/// <c>Text="{Binding TrackCount, Converter={StaticResource LocalizedFormat}, ConverterParameter=Common_TrackCountFormat}"</c>
/// gives "Tracks: 12" / "Треків: 12". (StringFormat in XAML cannot be localized.)
/// </summary>
public sealed class LocalizedFormatConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        parameter is string key ? string.Format(culture, TrExtension.Get(key), value) : value;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
