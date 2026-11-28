namespace YtMusicPlayer.Controls;

/// <summary>
/// The player bar of the app frame (AppFrame). There is one for the whole app (SharedChrome): the
/// page on screen holds it. It shows the app-wide PlayerViewModel.
/// </summary>
public partial class PlayerBarView : ContentView
{
    public PlayerBarView()
    {
        InitializeComponent();

        // The other platform's layout is removed, not just hidden: a hidden
        // view still updates its bindings (position text twice a second), and every text change
        // re-measures the page around it, which makes scrolling stutter on a phone.
#if WINDOWS
        ((Layout)PhoneBar.Parent).Remove(PhoneBar);
#else
        ((Layout)DesktopBar.Parent).Remove(DesktopBar);
#endif

        // Set right away, not in Loaded: the bar is hidden while nothing plays, and a hidden view
        // may never get Loaded - it would then stay without data and hidden forever.
        BindingContext = Application.Current?.Resources["Player"];
    }
}
