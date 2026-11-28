using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using ScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode;
using ScrollViewer = Microsoft.UI.Xaml.Controls.ScrollViewer;

namespace YtMusicPlayer.WinUI;

/// <summary>
/// Lets the mouse wheel scroll the page anywhere, also over horizontal shelves.
/// </summary>
/// <remarks>
/// A horizontal list in WinUI turns the wheel into sideways scrolling, so scrolling the home page
/// stopped on every shelf and moved the shelf instead. Catching the wheel before the shelf proved
/// unreliable (WinUI may handle it first), so the shelves simply do not scroll themselves: their
/// scroll mode is off, the wheel goes on to the page as usual, and sideways movement is done
/// here - Shift + wheel and a touchpad's sideways swipe move the shelf.
/// </remarks>
internal static class ShelfWheelScrolling
{
    // Pixels per wheel notch (one notch reports a delta of 120).
    private const double PixelsPerNotch = 100;

    public static void Register()
    {
        CollectionViewHandler.Mapper.AppendToMapping(nameof(ShelfWheelScrolling), (handler, view) =>
        {
            if (IsHorizontal(view) && handler.PlatformView is ListViewBase list)
            {
                Hook(list);
            }
        });

        // The genre chips on the home page are a horizontal ScrollView.
        ScrollViewHandler.Mapper.AppendToMapping(nameof(ShelfWheelScrolling), (handler, view) =>
        {
            if (view.Orientation == Microsoft.Maui.ScrollOrientation.Horizontal)
            {
                Hook(handler.PlatformView);
            }
        });
    }

    private static bool IsHorizontal(Microsoft.Maui.Controls.ItemsView view) => view is StructuredItemsView
    {
        ItemsLayout: LinearItemsLayout { Orientation: ItemsLayoutOrientation.Horizontal }
            or GridItemsLayout { Orientation: ItemsLayoutOrientation.Horizontal },
    };

    private static void Hook(FrameworkElement shelf)
    {
        DisableOwnScrolling(shelf);

        // MAUI may set the scroll mode again when the shelf appears: switch it off once more then.
        shelf.Loaded -= OnLoaded;
        shelf.Loaded += OnLoaded;
        shelf.PointerWheelChanged -= OnWheel;
        shelf.PointerWheelChanged += OnWheel;
    }

    private static void OnLoaded(object sender, RoutedEventArgs e) => DisableOwnScrolling((FrameworkElement)sender);

    private static void DisableOwnScrolling(FrameworkElement shelf)
    {
        if (shelf is ScrollViewer scroller)
        {
            scroller.HorizontalScrollMode = ScrollMode.Disabled;
            return;
        }

        // A list passes this to the scroller inside its template.
        ScrollViewer.SetHorizontalScrollMode(shelf, ScrollMode.Disabled);
        if (FindChild<ScrollViewer>(shelf) is { } inner)
        {
            inner.HorizontalScrollMode = ScrollMode.Disabled;
        }
    }

    // The plain wheel is not handled here, so it travels on to the page. Sideways input moves the shelf.
    private static void OnWheel(object sender, PointerRoutedEventArgs args)
    {
        var shelf = (FrameworkElement)sender;
        var point = args.GetCurrentPoint(shelf);
        var shift = args.KeyModifiers.HasFlag(Windows.System.VirtualKeyModifiers.Shift);
        if (!point.Properties.IsHorizontalMouseWheel && !shift)
        {
            return;
        }

        if ((shelf as ScrollViewer ?? FindChild<ScrollViewer>(shelf)) is not { } scroller)
        {
            return;
        }

        // A sideways swipe reports "right" as positive; Shift + wheel down (negative) also means right.
        var delta = point.Properties.MouseWheelDelta / 120d * PixelsPerNotch;
        var offset = point.Properties.IsHorizontalMouseWheel ? scroller.HorizontalOffset + delta : scroller.HorizontalOffset - delta;
        scroller.ChangeView(Math.Clamp(offset, 0, scroller.ScrollableWidth), null, null, disableAnimation: false);
        args.Handled = true;
    }

    private static T? FindChild<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found)
            {
                return found;
            }

            if (FindChild<T>(child) is { } deeper)
            {
                return deeper;
            }
        }

        return null;
    }
}
