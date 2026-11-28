using Android.App;
using Android.Content.PM;

namespace YtMusicPlayer;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    ResizeableActivity = true,
    LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode
        | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    // Every touch of the window passes here first; TouchRelease watches a hold that may become a drag.
    public override bool DispatchTouchEvent(Android.Views.MotionEvent? e)
    {
        if (e is not null)
        {
            TouchRelease.OnTouch(e);
        }

        return base.DispatchTouchEvent(e);
    }
}
