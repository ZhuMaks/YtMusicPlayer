namespace YtMusicPlayer.Controls;

/// <summary>
/// The player bar of the app frame (AppFrame). Every page has its own instance; all of them show
/// the one app-wide PlayerViewModel.
/// </summary>
public partial class PlayerBarView : ContentView
{
    public PlayerBarView()
    {
        InitializeComponent();

        // Every page has a bar, so the other platform's layout is removed, not just hidden: a hidden
        // view still updates its bindings (position text twice a second), and every text change
        // re-measures the page around it, which makes scrolling stutter on a phone.
#if WINDOWS
        ((Layout)PhoneBar.Parent).Remove(PhoneBar);
#else
        ((Layout)DesktopBar.Parent).Remove(DesktopBar);
#endif

        // Set right away, not in Loaded: the bar is hidden while nothing plays, and a hidden view
        // may never get Loaded - it would then stay without data and hidden forever.
        // No leak: MAUI bindings listen to their source through weak references, so the
        // long-lived PlayerViewModel does not keep short-lived pages alive.
        BindingContext = Application.Current?.Resources["Player"];
    }
}
