using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Views;

namespace YtMusicPlayer.Services;

/// <summary><see cref="INavigationService"/> on top of .NET MAUI Shell routes.</summary>
public sealed class ShellNavigationService : INavigationService
{
    public Task OpenPlaylistAsync(PlaylistInfo playlist) => GoToPlaylistAsync(playlist);

    public Task OpenPlaylistAsync(Playlist playlist) => GoToPlaylistAsync(playlist);

    // ShellNavigationQueryParameters pass objects (not just strings) to the target page
    // and are not kept in navigation history.
    private static Task GoToPlaylistAsync(object playlist) =>
        Shell.Current.GoToAsync(PlaylistPage.Route, new ShellNavigationQueryParameters
        {
            [PlaylistPage.PlaylistParameter] = playlist,
        });
}
