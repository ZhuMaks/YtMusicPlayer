using YtMusicPlayer.Views;

namespace YtMusicPlayer;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();

        // Pages that are not tabs are opened by route; Shell creates them through DI.
        Routing.RegisterRoute(PlaylistPage.Route, typeof(PlaylistPage));
        Routing.RegisterRoute(QueuePage.Route, typeof(QueuePage));
        Routing.RegisterRoute(SettingsPage.Route, typeof(SettingsPage));
        Routing.RegisterRoute(LyricsPage.Route, typeof(LyricsPage));
        Routing.RegisterRoute(ArtistPage.Route, typeof(ArtistPage));
        Routing.RegisterRoute(DownloadsPage.Route, typeof(DownloadsPage));
        Routing.RegisterRoute(HistoryPage.Route, typeof(HistoryPage));
    }
}
