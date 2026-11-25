using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

/// <summary>Now playing + "Up next". Opened from the queue button of the player bar.</summary>
public partial class QueuePage : ContentPage
{
    /// <summary>Shell route of this page (registered in AppShell).</summary>
    public const string Route = "queue";

    private readonly PlayerViewModel _player;

    public QueuePage(PlayerViewModel player)
    {
        InitializeComponent();
        _player = player;

        // The other platform's layout is removed, not just hidden: a hidden view still updates its
        // bindings (position text twice a second), and every text change re-measures the page.
#if WINDOWS
        ((Layout)PhoneLayout.Parent).Remove(PhoneLayout);
#else
        ((Layout)DesktopLayout.Parent).Remove(DesktopLayout);
#endif

        // The page is short-lived, PlayerViewModel lives for the whole app: attach the bindings
        // only while the page is on screen, so the long-lived object never keeps a dead page alive.
        Loaded += (_, _) => BindingContext = player;
        Unloaded += (_, _) => BindingContext = null;
    }

    // The CollectionView already moved the item in UpNext; the view model makes the queue follow.
    private void OnReorderCompleted(object? sender, EventArgs e) => _player.SaveUpNextOrderCommand.Execute(null);
}
