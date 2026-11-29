using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace YtMusicPlayer.WinUI;

/// <summary>
/// Makes every list build only what is on screen and a little around it, and lets group headers
/// scroll with their rows.
/// </summary>
/// <remarks>
/// A WinUI list keeps items ready for four screens before and after the visible part
/// (CacheLength 4). For one long list that makes fast scrolling smooth, but a page has many lists:
/// each home shelf built nearly all of its cards, and every card is a whole MAUI view. Opening the
/// page (at start and after every tab switch, when WinUI builds its lists again) took 0.7-1.6 s.
/// One screen on each side still keeps scrolling smooth: the next items are built while the
/// visible ones scroll in.
/// </remarks>
internal static class ListRealization
{
    private const double CacheScreens = 1;

    public static void Register() =>
        CollectionViewHandler.Mapper.AppendToMapping(nameof(ListRealization), (handler, _) =>
        {
            if (handler.PlatformView is not ListViewBase list)
            {
                return;
            }

            // The panel exists once the list is in the window (and again if WinUI recreates it).
            list.Loaded -= OnLoaded;
            list.Loaded += OnLoaded;
            Apply(list);
        });

    private static void OnLoaded(object sender, RoutedEventArgs e) => Apply((ListViewBase)sender);

    private static void Apply(ListViewBase list)
    {
        switch (list.ItemsPanelRoot)
        {
            case ItemsStackPanel stack:
                if (stack.CacheLength != CacheScreens)
                {
                    stack.CacheLength = CacheScreens;
                }

                // Group headers ("Today", "Yesterday" in History) scroll with the list. WinUI keeps
                // them stuck at the top by default, and a header with no background then lay over
                // the rows scrolling under it.
                if (stack.AreStickyGroupHeadersEnabled)
                {
                    stack.AreStickyGroupHeadersEnabled = false;
                }

                break;
            case ItemsWrapGrid grid when grid.CacheLength != CacheScreens:
                grid.CacheLength = CacheScreens;
                break;
        }
    }
}
