using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

/// <summary>Tracks of one playlist. Opened by navigation, not a tab.</summary>
public partial class PlaylistPage : ContentPage
{
    /// <summary>Shell route of this page (registered in AppShell).</summary>
    public const string Route = "playlist";

    /// <summary>Navigation parameter carrying the PlaylistInfo to show.</summary>
    public const string PlaylistParameter = "Playlist";

    private readonly PlayerViewModel _player;

    public PlaylistPage(PlaylistViewModel viewModel, PlayerViewModel player)
    {
        InitializeComponent();
        BindingContext = viewModel;
        _player = player;

        // This page is created and thrown away on every visit, while PlayerViewModel lives for
        // the whole app. Bindings to it are attached while the page is shown and detached when
        // it leaves, so the long-lived object never keeps a dead page alive.
        Loaded += (_, _) => PlayerBar.BindingContext = _player;
        Unloaded += (_, _) => PlayerBar.BindingContext = null;
    }
}
