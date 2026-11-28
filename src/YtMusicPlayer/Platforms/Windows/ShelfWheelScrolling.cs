using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using ListViewSelectionMode = Microsoft.UI.Xaml.Controls.ListViewSelectionMode;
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
/// A shelf can also be dragged: press anywhere on it and pull left or right (as on a phone).
/// A drag never opens the item it started on.
/// </remarks>
internal static class ShelfWheelScrolling
{
    // Pixels per wheel notch (one notch reports a delta of 120).
    private const double PixelsPerNotch = 100;

    // How far the pointer moves before a press becomes a drag (a smaller move is still a click).
    private const double DragThreshold = 8;

    private static readonly ConditionalWeakTable<FrameworkElement, DragState> s_drags = new();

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

        // Items handle presses themselves (selection, buttons), so listen to handled events too.
        if (!s_drags.TryGetValue(shelf, out _))
        {
            s_drags.Add(shelf, new DragState());
            shelf.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnPressed), handledEventsToo: true);
            shelf.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(OnMoved), handledEventsToo: true);
            shelf.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(OnReleased), handledEventsToo: true);
            shelf.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(OnCaptureLost), handledEventsToo: true);
        }
    }

    private static void OnPressed(object sender, PointerRoutedEventArgs args)
    {
        var shelf = (FrameworkElement)sender;
        var point = args.GetCurrentPoint(shelf);
        if (!s_drags.TryGetValue(shelf, out var drag) || !point.Properties.IsLeftButtonPressed
            || (shelf as ScrollViewer ?? FindChild<ScrollViewer>(shelf)) is not { } scroller)
        {
            return;
        }

        drag.Scroller = scroller;
        drag.PointerId = args.Pointer.PointerId;
        drag.StartX = point.Position.X;
        drag.StartOffset = scroller.HorizontalOffset;
        drag.IsPressed = true;
        drag.IsDragging = false;
    }

    private static void OnMoved(object sender, PointerRoutedEventArgs args)
    {
        var shelf = (FrameworkElement)sender;
        if (!s_drags.TryGetValue(shelf, out var drag) || !drag.IsPressed || drag.PointerId != args.Pointer.PointerId
            || drag.Scroller is not { } scroller)
        {
            return;
        }

        var dx = args.GetCurrentPoint(shelf).Position.X - drag.StartX;
        if (!drag.IsDragging)
        {
            if (Math.Abs(dx) < DragThreshold || scroller.ScrollableWidth <= 0)
            {
                return;
            }

            // From here on it is a drag: the shelf takes the pointer from the item under it, and the
            // list stops selecting, so letting go does not open that item.
            drag.IsDragging = true;
            shelf.CapturePointer(args.Pointer);
            if (shelf is ListViewBase list)
            {
                drag.SelectionMode = list.SelectionMode;
                list.SelectionMode = ListViewSelectionMode.None;
            }
        }

        scroller.ChangeView(Math.Clamp(drag.StartOffset - dx, 0, scroller.ScrollableWidth), null, null, disableAnimation: true);
        args.Handled = true;
    }

    private static void OnReleased(object sender, PointerRoutedEventArgs args)
    {
        var shelf = (FrameworkElement)sender;
        if (s_drags.TryGetValue(shelf, out var drag) && drag.IsDragging)
        {
            args.Handled = true;
            shelf.ReleasePointerCapture(args.Pointer);
        }

        EndDrag(shelf);
    }

    private static void OnCaptureLost(object sender, PointerRoutedEventArgs args)
    {
        var shelf = (FrameworkElement)sender;
        if (s_drags.TryGetValue(shelf, out var drag) && drag.IsDragging && drag.PointerId == args.Pointer.PointerId)
        {
            EndDrag(shelf);
        }
    }

    private static void EndDrag(FrameworkElement shelf)
    {
        if (!s_drags.TryGetValue(shelf, out var drag))
        {
            return;
        }

        var wasDragging = drag.IsDragging;
        drag.IsPressed = false;
        drag.IsDragging = false;
        if (wasDragging && shelf is ListViewBase list && drag.SelectionMode is { } mode)
        {
            // Back to selecting once this release has been processed, so it can't select anything.
            drag.SelectionMode = null;
            shelf.DispatcherQueue.TryEnqueue(() => list.SelectionMode = mode);
        }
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

    private sealed class DragState
    {
        public ScrollViewer? Scroller { get; set; }

        public uint PointerId { get; set; }

        public double StartX { get; set; }

        public double StartOffset { get; set; }

        public bool IsPressed { get; set; }

        public bool IsDragging { get; set; }

        public ListViewSelectionMode? SelectionMode { get; set; }
    }
}
