using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

/// <summary>Now playing + "Up next". Opened from the queue button of the player bar.</summary>
public partial class QueuePage : ContentPage
{
    /// <summary>Shell route of this page (registered in AppShell).</summary>
    public const string Route = "queue";

    private readonly PlayerViewModel _player;
    private bool _narrow;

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

    // Wide window: now playing on the left, up next on the right. Narrow: the now playing column
    // goes into the head of the up next list, so the whole page scrolls as one (like on a phone).
    // The cover takes what is left after the texts and buttons, so nothing falls off the bottom.
    private void ArrangeDesktop()
    {
        var width = DesktopLayout.Width;
        var height = DesktopLayout.Height;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var narrow = width < 820;
        if (narrow != _narrow)
        {
            _narrow = narrow;
            if (narrow)
            {
                NowPlayingPane.Content = null;
                NarrowSummaryHost.Content = NowPlayingSummary;
                NowPlayingPane.IsVisible = false;
                DesktopLayout.ColumnDefinitions = new ColumnDefinitionCollection(new ColumnDefinition(GridLength.Star));
                Grid.SetColumn(UpNextList, 0);
            }
            else
            {
                NarrowSummaryHost.Content = null;
                NowPlayingPane.Content = NowPlayingSummary;
                NowPlayingPane.IsVisible = true;
                DesktopLayout.ColumnDefinitions = new ColumnDefinitionCollection(
                    new ColumnDefinition(new GridLength(2, GridUnitType.Star)), new ColumnDefinition(new GridLength(3, GridUnitType.Star)));
                Grid.SetColumn(UpNextList, 1);
            }
        }

        // Wide: room for the caption, title, numbers and the button row under the cover (~250 px).
        // Narrow: the list scrolls, so a fixed share of the height is enough.
        var columnWidth = narrow ? width - 48 : (width - 48 - 36) * 2 / 5;
        var byHeight = narrow ? height * 0.45 : height - 16 - 250;
        var cover = Math.Clamp(Math.Min(Math.Min(columnWidth, 440), byHeight), 140, 400);
        DesktopCover.WidthRequest = cover;
        DesktopCover.HeightRequest = cover;
    }

    // The CollectionView already moved the item in UpNext; the view model makes the queue follow.
    private void OnReorderCompleted(object? sender, EventArgs e) => _player.SaveUpNextOrderCommand.Execute(null);
}
