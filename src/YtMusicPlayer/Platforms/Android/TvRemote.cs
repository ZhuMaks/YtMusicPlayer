using Android.App;
using Android.Content;
using Android.Graphics.Drawables;
using Android.Views;
using Microsoft.Maui.Handlers;
using AView = Android.Views.View;
using MView = Microsoft.Maui.Controls.View;

namespace YtMusicPlayer;

/// <summary>
/// Android TV: everything that can be tapped can also be reached with the remote's arrows and
/// pressed with OK, and the item that has the focus is outlined.
/// </summary>
/// <remarks>
/// On a phone nothing here runs. On a TV:
/// - list items (cards, track rows) are already focusable, because their container selects them
///   on click, but nothing showed where the focus was: the focused view gets an outline;
/// - views with a tap gesture (a Border, the player bar) are not focusable at all on Android: they
///   become focusable, and OK / Enter runs their tap commands. Holding OK on a list item still opens
///   its menu, through the item's long click (see ItemMenu).
/// </remarks>
internal static class TvRemote
{
    private static bool? s_isTv;

    /// <summary>True on Android TV and Google TV.</summary>
    public static bool IsTv(Context context) =>
        s_isTv ??= (context.GetSystemService(Context.UiModeService) as UiModeManager)?.CurrentModeType == Android.Content.Res.UiMode.TypeTelevision;

    /// <summary>Makes views with a tap gesture reachable with the remote (TV only).</summary>
    public static void Register() =>
        ViewHandler.ViewMapper.AppendToMapping(nameof(TvRemote), (handler, view) =>
        {
            if (handler.PlatformView is AView platform && view is MView mauiView
                && IsTv(platform.Context!) && mauiView.GestureRecognizers.OfType<TapGestureRecognizer>().Any()
                && !platform.Focusable)
            {
                platform.Focusable = true;
                platform.FocusableInTouchMode = false;
                platform.KeyPress += (_, e) => OnKey(mauiView, e);
            }
        });

    /// <summary>Outlines whichever view has the focus (TV only).</summary>
    public static void Attach(Activity activity)
    {
        if (!IsTv(activity) || activity.Window?.DecorView is not { } root)
        {
            return;
        }

        root.ViewTreeObserver!.GlobalFocusChange += (_, e) =>
        {
            // Our own outline goes; a foreground the view had before stays untouched.
            if (e.OldFocus is { } old && old.Foreground is FocusOutline)
            {
                old.Foreground = null;
            }

            if (e.NewFocus is { } focused && focused.Foreground is null)
            {
                focused.Foreground = new FocusOutline(activity.Resources!);
            }
        };
    }

    private static void OnKey(MView view, AView.KeyEventArgs e)
    {
        if (e.KeyCode is not (Keycode.DpadCenter or Keycode.Enter or Keycode.NumpadEnter or Keycode.ButtonA))
        {
            e.Handled = false;
            return;
        }

        e.Handled = true;
        if (e.Event?.Action != KeyEventActions.Up)
        {
            return;
        }

        foreach (var tap in view.GestureRecognizers.OfType<TapGestureRecognizer>())
        {
            if (tap.Command is { } command && command.CanExecute(tap.CommandParameter))
            {
                command.Execute(tap.CommandParameter);
            }
        }
    }

    // A white rounded outline over a faint light layer, drawn on top of the focused view.
    private sealed class FocusOutline : GradientDrawable
    {
        public FocusOutline(Android.Content.Res.Resources resources)
        {
            var density = resources.DisplayMetrics!.Density;
            SetShape(ShapeType.Rectangle);
            SetCornerRadius(10 * density);
            SetColor(Android.Graphics.Color.Argb(0x26, 0xFF, 0xFF, 0xFF));
            SetStroke((int)Math.Round(3 * density), Android.Graphics.Color.White);
        }
    }
}
