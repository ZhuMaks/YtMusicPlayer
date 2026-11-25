using System.Globalization;

namespace YtMusicPlayer.Converters;

/// <summary>
/// Turns a cover URL into a NEW ImageSource every time. An ImageSource object can be shown by only
/// one Image at a time in .NET MAUI, so one shared instance (bound to several player bars and the
/// "Now playing" page) left some of them empty. A fresh object per binding avoids that, and a new
/// object per track also makes sure the old picture is never left on screen.
/// </summary>
public sealed class UrlToImageSourceConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string url && Uri.TryCreate(url, UriKind.Absolute, out var uri)
            ? new UriImageSource { Uri = uri, CachingEnabled = true, CacheValidity = TimeSpan.FromDays(7) }
            : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
