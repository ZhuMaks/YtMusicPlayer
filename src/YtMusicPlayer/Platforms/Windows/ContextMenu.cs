using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using MenuFlyout = Microsoft.UI.Xaml.Controls.MenuFlyout;
using MenuFlyoutItem = Microsoft.UI.Xaml.Controls.MenuFlyoutItem;
using MenuFlyoutSeparator = Microsoft.UI.Xaml.Controls.MenuFlyoutSeparator;
using Point = Windows.Foundation.Point;
using SolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;

namespace YtMusicPlayer.Platforms.Windows;

/// <summary>
/// Item menus ("..." and right click) as a real Windows context menu at the mouse pointer, instead
/// of MAUI's action sheet dialog in the middle of the window: items light up under the mouse, the
/// arrow keys and Enter work, Esc or a click elsewhere closes it - like every menu in Windows.
/// </summary>
internal static class ContextMenu
{
    private static UIElement? s_root;
    private static Point s_lastPointer;

    /// <summary>Follows the pointer over the window, so the menu opens where the click was.</summary>
    public static void Attach(Microsoft.UI.Xaml.Window window)
    {
        if (window.Content is not UIElement root)
        {
            return;
        }

        s_root = root;
        var remember = new PointerEventHandler((_, e) => s_lastPointer = e.GetCurrentPoint(root).Position);
        root.AddHandler(UIElement.PointerPressedEvent, remember, handledEventsToo: true);
        root.AddHandler(UIElement.PointerMovedEvent, remember, handledEventsToo: true);
    }

    /// <summary>Shows the menu and returns the chosen item, or null when it was closed without a choice.</summary>
    /// <returns>Null if the window is not ready (the caller then falls back to the dialog).</returns>
    public static Task<string?>? Show(string title, IReadOnlyList<string> options, string? destructive)
    {
        if (s_root?.XamlRoot is null)
        {
            return null;
        }

        var result = new TaskCompletionSource<string?>();
        string? chosen = null;
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };

        // The title (track or playlist name) as a quiet heading that can't be clicked.
        menu.Items.Add(new MenuFlyoutItem { Text = title, IsEnabled = false, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        menu.Items.Add(new MenuFlyoutSeparator());

        foreach (var option in options)
        {
            menu.Items.Add(CreateItem(option, () => chosen = option));
        }

        if (destructive is not null)
        {
            menu.Items.Add(new MenuFlyoutSeparator());
            var item = CreateItem(destructive, () => chosen = destructive);
            item.Foreground = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(0xFF, 0xFF, 0x5A, 0x70));
            menu.Items.Add(item);
        }

        menu.Closed += (_, _) => result.TrySetResult(chosen);
        menu.ShowAt(s_root, new FlyoutShowOptions { Position = s_lastPointer, ShowMode = FlyoutShowMode.Standard });
        return result.Task;
    }

    private static MenuFlyoutItem CreateItem(string text, Action onClick)
    {
        var item = new MenuFlyoutItem { Text = text, MinWidth = 220 };
        item.Click += (_, _) => onClick();
        return item;
    }
}
