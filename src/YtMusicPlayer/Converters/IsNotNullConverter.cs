using System.Globalization;

namespace YtMusicPlayer.Converters;

/// <summary>True when the bound value is not null (e.g. to hide a label for missing data).</summary>
public sealed class IsNotNullConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
