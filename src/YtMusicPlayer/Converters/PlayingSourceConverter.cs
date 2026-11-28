using System.Globalization;
using YtMusicPlayer.Resources.Strings;

namespace YtMusicPlayer.Converters;

/// <summary>
/// "Is this playlist or mix the one playing?" for cards and the playlist page.
/// Values: the item's id, <c>PlayerViewModel.CurrentSourceId</c>, and (for "icon" / "text")
/// <c>PlayerViewModel.IsPlaying</c>.
/// Parameter: none - true when it is the playing list (the "playing" badge);
/// "icon" - pause icon while it plays, play icon otherwise; "text" - "Pause" or "Play".
/// </summary>
public sealed class PlayingSourceConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        var isSource = values.Length >= 2 && values[0] is string id && id.Length > 0 && values[1] is string current && current == id;
        var playing = isSource && values.Length >= 3 && values[2] is true;
        return parameter switch
        {
            "icon" => playing ? "icon_pause.png" : "icon_play.png",
            "text" => playing ? AppResources.Playlist_Pause : AppResources.Playlist_Play,
            _ => isSource,
        };
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
