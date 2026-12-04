using System.Globalization;
using YtMusicPlayer.Controls;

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
        CoverImage.Usable(value as string) is { } url && Uri.TryCreate(url, UriKind.Absolute, out var uri)
            ? uri.IsFile ? ImageSource.FromFile(uri.LocalPath) : CoverImage.FromUri(uri)
            : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
