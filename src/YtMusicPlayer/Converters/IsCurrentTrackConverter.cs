using System.Globalization;

namespace YtMusicPlayer.Converters;

/// <summary>
/// MultiBinding converter: [row track id, playing track id] → is this row the playing track.
/// With ConverterParameter "background" it returns the row background instead: the raised surface
/// for the playing track (the same tone as a hovered row), transparent for the others.
/// </summary>
public sealed class IsCurrentTrackConverter : IMultiValueConverter
{
    public object Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        var isCurrent = values is [string rowId, string currentId, ..] && rowId == currentId;

        var color = isCurrent && Application.Current!.Resources.TryGetValue("SurfaceRaised", out var raised) ? (Color)raised : null;
        return parameter switch
        {
            "background" => color ?? Colors.Transparent,

            // As a brush: none for other rows, so the row's own background (the hover tint) shows.
            "brush" => color is null ? null! : new SolidColorBrush(color),
            _ => isCurrent,
        };
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
