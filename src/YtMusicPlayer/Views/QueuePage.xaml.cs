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
        DesktopLayout.SizeChanged += (_, _) => ArrangeDesktop();
#else
        ((Layout)DesktopLayout.Parent).Remove(DesktopLayout);
#endif

        // The page is short-lived, PlayerViewModel lives for the whole app: attach the bindings
        // only while the page is on screen, so the long-lived object never keeps a dead page alive.
        Loaded += (_, _) => BindingContext = player;
        Unloaded += (_, _) => BindingContext = null;
    }

    // Wide window: now playing on the left, up next on the right. Narrow: one above the other.
    // The cover takes what is left after the texts and buttons, so nothing falls off the bottom.
    private void ArrangeDesktop()
    {
        var width = DesktopLayout.Width;
        var height = DesktopLayout.Height;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var narrow = width < 760;
        if (narrow != (DesktopLayout.ColumnDefinitions.Count == 1))
        {
            DesktopLayout.ColumnDefinitions = narrow
                ? new ColumnDefinitionCollection(new ColumnDefinition(GridLength.Star))
                : new ColumnDefinitionCollection(new ColumnDefinition(new GridLength(2, GridUnitType.Star)), new ColumnDefinition(new GridLength(3, GridUnitType.Star)));
            DesktopLayout.RowDefinitions = narrow
                ? new RowDefinitionCollection(new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star))
                : new RowDefinitionCollection(new RowDefinition(GridLength.Star));
            DesktopLayout.RowSpacing = narrow ? 20 : 0;
            Grid.SetColumn(UpNextPane, narrow ? 0 : 1);
            Grid.SetRow(UpNextPane, narrow ? 1 : 0);
        }

        // Room for caption, title, stats and two rows of buttons under the cover (about 300 px).
        var columnWidth = narrow ? width - 56 : (width - 56 - 40) * 2 / 5;
        var byHeight = narrow ? height * 0.35 : height - 40 - 300;
        var cover = Math.Clamp(Math.Min(columnWidth, byHeight), 120, 400);
        DesktopCover.WidthRequest = cover;
        DesktopCover.HeightRequest = cover;
    }

    // The CollectionView already moved the item in UpNext; the view model makes the queue follow.
    private void OnReorderCompleted(object? sender, EventArgs e) => _player.SaveUpNextOrderCommand.Execute(null);
}
