using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

/// <summary>Now playing + "Up next". Opened from the queue button of the player bar.</summary>
public partial class QueuePage : ContentPage
{
    /// <summary>Shell route of this page (registered in AppShell).</summary>
    public const string Route = "queue";

    public QueuePage(PlayerViewModel player)
    {
        InitializeComponent();

        // The page is short-lived, PlayerViewModel lives for the whole app: attach the bindings
        // only while the page is on screen, so the long-lived object never keeps a dead page alive.
        Loaded += (_, _) => BindingContext = player;
        Unloaded += (_, _) => BindingContext = null;
    }
}
