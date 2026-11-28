using Android.Views;

namespace YtMusicPlayer;

/// <summary>
/// Tells, when the finger leaves the screen, whether it moved since a given moment - for a hold
/// that may turn into a drag (see ItemMenu).
/// </summary>
/// <remarks>
/// Fed with every touch of the window (MainActivity.DispatchTouchEvent), because once a list
/// starts dragging an item it takes all further touches, so the item itself never hears the
/// finger go up.
/// </remarks>
internal static class TouchRelease
{
    private static Action<bool>? s_pending;
    private static float s_startX;
    private static float s_startY;
    private static float s_slop;
    private static bool s_moved;

    /// <summary>
    /// Calls <paramref name="onRelease"/> once, when the current touch ends, with whether the finger
    /// moved more than a touch slop from where it is now.
    /// </summary>
    public static void WhenReleased(Android.Content.Context context, Action<bool> onRelease)
    {
        s_pending = onRelease;
        s_moved = false;
        s_slop = ViewConfiguration.Get(context)?.ScaledTouchSlop ?? 16;
        s_startX = float.NaN;
    }

    public static void OnTouch(MotionEvent e)
    {
        if (s_pending is null)
        {
            return;
        }

        switch (e.ActionMasked)
        {
            case MotionEventActions.Move:
                // The first move after the hold is where the finger rests now.
                if (float.IsNaN(s_startX))
                {
                    (s_startX, s_startY) = (e.RawX, e.RawY);
                }
                else if (Math.Abs(e.RawX - s_startX) > s_slop || Math.Abs(e.RawY - s_startY) > s_slop)
                {
                    s_moved = true;
                }

                break;
            case MotionEventActions.Up:
            case MotionEventActions.Cancel:
                var pending = s_pending;
                s_pending = null;
                pending(s_moved || e.ActionMasked == MotionEventActions.Cancel);
                break;
        }
    }
}
