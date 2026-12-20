using Android.App;
using Android.Content;
using Android.Content.PM;

namespace YtMusicPlayer;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    ResizeableActivity = true,
    LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode
        | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
// Android TV's launcher lists only apps with this category (and shows their banner).
[IntentFilter(new[] { Intent.ActionMain }, Categories = new[] { "android.intent.category.LEANBACK_LAUNCHER" })]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Android.OS.Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // Android TV: outline the item the remote's focus is on.
        TvRemote.Attach(this);
    }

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
