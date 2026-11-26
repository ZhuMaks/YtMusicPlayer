using YtMusicPlayer.Core.Models;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Services;

/// <summary>
/// Page navigation for ViewModels. ViewModels depend on this interface instead of Shell,
/// so they stay free of UI framework calls and can be unit-tested.
/// </summary>
public interface INavigationService
{
    /// <summary>Opens the page with the tracks described by <paramref name="request"/>.</summary>
    Task OpenPlaylistAsync(PlaylistRequest request);

    /// <summary>Opens the "Up next" page, or closes it when it is already open.</summary>
    Task ToggleQueueAsync();

    /// <summary>Goes back to the previous page.</summary>
    Task GoBackAsync();

    /// <summary>Opens the author page of the channel that uploaded <paramref name="track"/>.</summary>
    Task OpenArtistAsync(Track track);

    /// <summary>Opens the full listening history.</summary>
    Task OpenHistoryAsync();

    /// <summary>Opens the tracks downloaded to this device.</summary>
    Task OpenDownloadsAsync();

    /// <summary>Opens the lyrics of the playing track.</summary>
    Task OpenLyricsAsync();

    /// <summary>Switches to the Account tab (sign-in).</summary>
    Task OpenAccountAsync();
}
