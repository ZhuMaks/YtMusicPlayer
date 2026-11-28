using YtMusicPlayer.Views;

namespace YtMusicPlayer;

public partial class AppShell : Shell
{
    // The tab pages by route (AppShell.xaml).
    private static readonly Dictionary<string, Type> s_tabPages = new(StringComparer.Ordinal)
    {
        ["home"] = typeof(HomePage),
        ["search"] = typeof(SearchPage),
        ["library"] = typeof(LibraryPage),
        ["account"] = typeof(AccountPage),
    };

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

        Loaded += (_, _) => Dispatcher.DispatchDelayed(TimeSpan.FromSeconds(3), PrepareTabs);
    }

    /// <summary>
    /// Builds the tab pages a few seconds after start, while the user looks at Home, instead of on
    /// the first click of each tab: building a page (its XAML and lists) is what made the first
    /// switch to a tab slow. One page per UI turn, so nothing stutters while they are built.
    /// </summary>
    private void PrepareTabs()
    {
        var services = Handler?.MauiContext?.Services;
        if (services is null)
        {
            return;
        }

        var pending = new Queue<ShellContent>(Items.SelectMany(i => i.Items).SelectMany(s => s.Items)
            .Where(IsNotBuilt));

        void BuildNext()
        {
            if (!pending.TryDequeue(out var content))
            {
                return;
            }

            // The same page Shell would create from the template, through DI.
            if (IsNotBuilt(content) && s_tabPages.TryGetValue(content.Route, out var type)
                && services.GetService(type) is Page page)
            {
                content.Content = page;
            }

            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(300), BuildNext);
        }

        BuildNext();
    }

    // A tab the user already opened has its page (Shell keeps it); only the others are built here.
    private static bool IsNotBuilt(ShellContent content) =>
        content.Content is null && ((IShellContentController)content).Page is null;
}
