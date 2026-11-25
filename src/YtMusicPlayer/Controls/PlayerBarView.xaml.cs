namespace YtMusicPlayer.Controls;

/// <summary>
/// The player bar of the app layout (Layout.xaml). Every page gets its own instance from the
/// layout template; all of them show the one app-wide PlayerViewModel.
/// </summary>
public partial class PlayerBarView : ContentView
{
    public PlayerBarView()
    {
        InitializeComponent();

        // PlayerViewModel lives for the whole app, pages like PlaylistPage only for one visit.
        // Attaching while loaded and detaching on unload means the long-lived view model never
        // keeps a page alive that Shell has already thrown away.
        Loaded += (_, _) => BindingContext = Application.Current?.Resources["Player"];
        Unloaded += (_, _) => BindingContext = null;
    }
}
