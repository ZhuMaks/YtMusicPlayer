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

        // Set right away, not in Loaded: the bar is hidden while nothing plays, and a hidden view
        // may never get Loaded - it would then stay without data and hidden forever.
        // No leak: MAUI bindings listen to their source through weak references, so the
        // long-lived PlayerViewModel does not keep short-lived pages alive.
        BindingContext = Application.Current?.Resources["Player"];
    }
}
