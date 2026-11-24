using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

public partial class LibraryPage : ContentPage
{
    private readonly LibraryViewModel _viewModel;

    public LibraryPage(LibraryViewModel viewModel, PlayerViewModel player)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
        PlayerBar.BindingContext = player;
    }

    // Reload every time the tab is opened: likes and plays happen elsewhere.
    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.LoadCommand.Execute(null);
    }
}
