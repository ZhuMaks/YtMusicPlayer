namespace YtMusicPlayer.Controls;

/// <summary>
/// Runs the work that follows dragging an item to a new place (saving the order) once, when the
/// drag is really over.
/// </summary>
/// <remarks>
/// On Android MAUI raises ReorderCompleted after every single step of a drag, while the finger is
/// still down. Saving there - and in "Up next" rebuilding the list from the new queue - ended the
/// drag after one row, so a track could only be moved one place at a time. There the work waits
/// for the finger to leave the screen (TouchRelease); each step only replaces the waiting work.
/// On Windows the event already comes when the item is dropped.
/// </remarks>
internal static class ReorderFinished
{
    public static void Then(Action action)
    {
#if ANDROID
        TouchRelease.WhenReleased(Platform.AppContext, _ => action());
#else
        action();
#endif
    }
}
