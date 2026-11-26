using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace YtMusicPlayer.WinUI;

/// <summary>
/// Lets the mouse wheel scroll the page over horizontal shelves.
/// </summary>
/// <remarks>
/// A horizontal list in WinUI turns the wheel into sideways scrolling, so scrolling the home page
/// down got stuck on every shelf (it stopped and moved the shelf a bit instead). Here the wheel
/// over a horizontal shelf scrolls the page; Shift + wheel, a touchpad's sideways swipe and the
/// shelf's scroll bar still move the shelf.
/// </remarks>
internal static class ShelfWheelScrolling
{
    public static void Register() =>
        CollectionViewHandler.Mapper.AppendToMapping("ShelfWheelScrolling", (handler, view) =>
        {
            if (!IsHorizontal(view) || handler.PlatformView is not FrameworkElement list)
            {
                return;
            }

            list.Loaded -= OnLoaded;
            list.Loaded += OnLoaded;
        });

    private static bool IsHorizontal(Microsoft.Maui.Controls.ItemsView view) => view is StructuredItemsView
    {
        ItemsLayout: LinearItemsLayout { Orientation: ItemsLayoutOrientation.Horizontal }
            or GridItemsLayout { Orientation: ItemsLayoutOrientation.Horizontal },
    };

    // Content of each hooked shelf -> its scroller; weak, so shelves that are gone are not kept alive.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UIElement, ScrollViewer> s_shelves = [];

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Loaded comes again each time the page shows: hook each shelf once.
        if (FindChild<ScrollViewer>((DependencyObject)sender) is not { Content: UIElement content } shelf
            || s_shelves.TryGetValue(content, out _))
        {
            return;
        }

        // On the shelf's content: the event reaches it before the shelf's own scroller.
        s_shelves.Add(content, shelf);
        content.PointerWheelChanged += OnWheel;
    }

    private static void OnWheel(object sender, PointerRoutedEventArgs args)
    {
        var content = (UIElement)sender;
        var point = args.GetCurrentPoint(content);
        var shift = args.KeyModifiers.HasFlag(Windows.System.VirtualKeyModifiers.Shift);
        if (point.Properties.IsHorizontalMouseWheel
            || shift
            || !s_shelves.TryGetValue(content, out var shelf)
            || FindAncestor<ScrollViewer>(shelf) is not { } page)
        {
            return;
        }

        page.ChangeView(null, page.VerticalOffset - point.Properties.MouseWheelDelta, null, disableAnimation: false);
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

    private static T? FindAncestor<T>(DependencyObject element)
        where T : DependencyObject
    {
        for (var parent = VisualTreeHelper.GetParent(element); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is T found)
            {
                return found;
            }
        }

        return null;
    }
}
