using System.Globalization;

namespace YtMusicPlayer.Converters;

/// <summary>XAML converter: <see cref="TimeSpan"/> → "3:07".</summary>
public sealed class TimeSpanToTextConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is TimeSpan time ? TimeFormatter.Format(time) : string.Empty;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
