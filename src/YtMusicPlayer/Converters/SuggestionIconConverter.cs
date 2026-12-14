using System.Globalization;

namespace YtMusicPlayer.Converters;

/// <summary>Icon of a search suggestion: a clock for an own earlier query, a magnifier for YouTube's.</summary>
public sealed class SuggestionIconConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        ImageSource.FromFile(value is true ? "icon_history.png" : "tab_search.png");

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
