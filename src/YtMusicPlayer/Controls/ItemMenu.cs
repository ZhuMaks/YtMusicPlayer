using System.Windows.Input;

namespace YtMusicPlayer.Controls;

/// <summary>
/// Opens an item's menu by holding it (phone) or right-clicking it (PC), on any card or row:
/// <c>controls:ItemMenu.Command="{Binding ShowCommand, Source={StaticResource TrackMenu}}"</c>
/// with <c>controls:ItemMenu.Parameter="{Binding .}"</c>.
/// </summary>
/// <remarks>
/// MAUI has no long-press gesture, and a gesture recognizer on a list item would swallow the tap
/// that selects it. So this goes to the native view instead:
/// - Android: the long-click listener of the list's own item container (the parent of the template),
///   the same view whose click selects the item, so tap and hold both keep working.
/// - Windows: the RightTapped event (mouse right button, a pen barrel button or a touch hold).
/// The parameter is read at the moment of the press, because lists reuse their views for other items.
/// In a list whose items can be dragged (own playlist, up next) holding also starts the drag on
/// Android, so there the menu opens only if the finger is lifted without moving.
/// </remarks>
public static class ItemMenu
{
    public static readonly BindableProperty CommandProperty =
        BindableProperty.CreateAttached("Command", typeof(ICommand), typeof(ItemMenu), null, propertyChanged: OnCommandChanged);

    public static readonly BindableProperty ParameterProperty =
        BindableProperty.CreateAttached("Parameter", typeof(object), typeof(ItemMenu), null);

    // Set once the native view is hooked, so a recycled view is not hooked twice.
    private static readonly BindableProperty HookedProperty =
        BindableProperty.CreateAttached("Hooked", typeof(object), typeof(ItemMenu), null);

    public static ICommand? GetCommand(BindableObject view) => (ICommand?)view.GetValue(CommandProperty);

    public static void SetCommand(BindableObject view, ICommand? value) => view.SetValue(CommandProperty, value);

    public static object? GetParameter(BindableObject view) => view.GetValue(ParameterProperty);

    public static void SetParameter(BindableObject view, object? value) => view.SetValue(ParameterProperty, value);

    private static void OnCommandChanged(BindableObject bindable, object? oldValue, object? newValue)
    {
        if (bindable is not VisualElement view || oldValue is not null)
        {
            return;
        }

        // The native view exists once the item is on screen.
        view.Loaded += (_, _) => Hook(view);
        if (view.IsLoaded)
        {
            Hook(view);
        }
    }

    private static void Invoke(VisualElement view)
    {
        var parameter = GetParameter(view);
        if (GetCommand(view) is { } command && command.CanExecute(parameter))
        {
            command.Execute(parameter);
        }
    }

    private static void Hook(VisualElement view)
    {
#if ANDROID
        if (view.Handler?.PlatformView is not Android.Views.View native)
        {
            return;
        }

        // In a CollectionView the item container is the parent; elsewhere the view itself.
        var target = native.Parent as Android.Views.View ?? native;
        if (ReferenceEquals(view.GetValue(HookedProperty), target))
        {
            return;
        }

        view.SetValue(HookedProperty, target);
        target.LongClickable = true;

        // Touch feedback: the ripple Android draws on a pressed list item (SoundCloud, Play Store),
        // drawn over the item as its foreground, in rounded corners like the hover tint on a PC.
        target.Foreground ??= CreateRipple(target.Context!);
        target.LongClick += (_, e) =>
        {
            // The usual "held" vibration of Android; needs no permission.
            target.PerformHapticFeedback(Android.Views.FeedbackConstants.LongPress);
            e.Handled = true; // no tap after the hold

            // In a list whose items can be dragged, holding also starts a drag. The menu then
            // waits for the finger: lifted where it was - the menu; moved - it was a drag.
            if (IsInReorderableList(view))
            {
                TouchRelease.WhenReleased(target.Context!, moved =>
                {
                    if (!moved)
                    {
                        Invoke(view);
                    }
                });
                return;
            }

            Invoke(view);
        };
#elif WINDOWS
        if (view.Handler?.PlatformView is not Microsoft.UI.Xaml.UIElement native
            || ReferenceEquals(view.GetValue(HookedProperty), native))
        {
            return;
        }

        view.SetValue(HookedProperty, native);
        native.RightTapped += (_, e) =>
        {
            Invoke(view);
            e.Handled = true;
        };
#endif
    }

#if ANDROID
    private static bool IsInReorderableList(Element view)
    {
        for (var parent = view.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is ReorderableItemsView list)
            {
                return list.CanReorderItems;
            }
        }

        return false;
    }

    private static Android.Graphics.Drawables.RippleDrawable CreateRipple(Android.Content.Context context)
    {
        var radius = 10 * context.Resources!.DisplayMetrics!.Density;
        var mask = new Android.Graphics.Drawables.GradientDrawable();
        mask.SetColor(Android.Graphics.Color.White);
        mask.SetCornerRadius(radius);
        var color = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Argb(0x40, 0xFF, 0xFF, 0xFF));
        return new Android.Graphics.Drawables.RippleDrawable(color, null, mask);
    }
#endif
}
