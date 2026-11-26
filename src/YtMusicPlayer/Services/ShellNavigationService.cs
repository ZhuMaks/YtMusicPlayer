using YtMusicPlayer.Core.Models;
using YtMusicPlayer.ViewModels;
using YtMusicPlayer.Views;

namespace YtMusicPlayer.Services;

/// <summary><see cref="INavigationService"/> on top of .NET MAUI Shell routes.</summary>
public sealed class ShellNavigationService : INavigationService
{
    public Task OpenPlaylistAsync(PlaylistRequest request) =>
        // ShellNavigationQueryParameters pass objects (not just strings) to the target page
        // and are not kept in navigation history.
        Shell.Current.GoToAsync(PlaylistPage.Route, new ShellNavigationQueryParameters
        {
            [PlaylistPage.PlaylistParameter] = request,
        });

    public Task GoBackAsync() => Shell.Current.GoToAsync("..");

    public Task OpenArtistAsync(Track track) =>
        Shell.Current.GoToAsync(ArtistPage.Route, new ShellNavigationQueryParameters
        {
            [ArtistPage.TrackParameter] = track,
        });

    public Task OpenHistoryAsync() => Shell.Current.GoToAsync(HistoryPage.Route);

    public Task OpenDownloadsAsync() => Shell.Current.GoToAsync(DownloadsPage.Route);

    public Task OpenLyricsAsync() => Shell.Current.GoToAsync(LyricsPage.Route);

    // "//" = absolute route: switches to the tab instead of pushing a page on the current one.
    public Task OpenAccountAsync() => Shell.Current.GoToAsync("//account");

    public Task ToggleQueueAsync() =>
        Shell.Current.CurrentPage is QueuePage
            ? Shell.Current.GoToAsync("..")
            : Shell.Current.GoToAsync(QueuePage.Route);
}
