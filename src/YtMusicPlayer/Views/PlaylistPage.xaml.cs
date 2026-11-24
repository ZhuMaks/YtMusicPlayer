using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

/// <summary>Tracks of one playlist. Opened by navigation, not a tab.</summary>
public partial class PlaylistPage : ContentPage
{
    /// <summary>Shell route of this page (registered in AppShell).</summary>
    public const string Route = "playlist";

    /// <summary>Navigation parameter carrying the PlaylistInfo to show.</summary>
    public const string PlaylistParameter = "Playlist";

    public PlaylistPage(PlaylistViewModel viewModel, PlayerViewModel player)
    {
        InitializeComponent();
        BindingContext = viewModel;
        PlayerBar.BindingContext = player;
    }
}
