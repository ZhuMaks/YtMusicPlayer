using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Services;

/// <summary>
/// Page navigation for ViewModels. ViewModels depend on this interface instead of Shell,
/// so they stay free of UI framework calls and can be unit-tested.
/// </summary>
public interface INavigationService
{
    /// <summary>Opens the page with the tracks of <paramref name="playlist"/>.</summary>
    Task OpenPlaylistAsync(PlaylistInfo playlist);

    /// <summary>Opens a playlist whose tracks are already known (generated mixes).</summary>
    Task OpenPlaylistAsync(Playlist playlist);
}
