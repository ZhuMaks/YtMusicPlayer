using YtMusicPlayer.Controls;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

/// <summary>Tracks of one playlist, mix or chart. Opened by navigation, not a tab.</summary>
public partial class PlaylistPage : ContentPage
{
    /// <summary>Shell route of this page (registered in AppShell).</summary>
    public const string Route = "playlist";

    /// <summary>Navigation parameter carrying the PlaylistRequest to show.</summary>
    public const string PlaylistParameter = "Playlist";

    private readonly PlaylistViewModel _viewModel;

    public PlaylistPage(PlaylistViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    // The CollectionView already moved the item in the ObservableCollection; the ViewModel stores it.
    // Saved once the drag is over, not after every row it passes (see ReorderFinished).
    private void OnReorderCompleted(object? sender, EventArgs e) =>
        ReorderFinished.Then(() => _viewModel.SaveOrderCommand.Execute(null));
}
