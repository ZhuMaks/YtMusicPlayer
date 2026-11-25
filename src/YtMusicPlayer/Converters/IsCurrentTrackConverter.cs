using System.Globalization;

namespace YtMusicPlayer.Converters;

/// <summary>
/// MultiBinding converter: [row track id, playing track id] → is this row the playing track.
/// With ConverterParameter "color" it returns the title colour instead (accent for the playing track).
/// </summary>
public sealed class IsCurrentTrackConverter : IMultiValueConverter
{
    public object Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        var isCurrent = values is [string rowId, string currentId, ..] && rowId == currentId;

        if (parameter as string != "color")
        {
            return isCurrent;
        }

        var key = isCurrent ? "Primary" : "TextPrimary";
        return Application.Current!.Resources.TryGetValue(key, out var color) ? color : Colors.White;
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
