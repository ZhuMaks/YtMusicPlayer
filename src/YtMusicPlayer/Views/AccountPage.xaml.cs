using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

public partial class AccountPage : ContentPage
{
    private readonly AccountViewModel _viewModel;

    public AccountPage(AccountViewModel viewModel, PlayerViewModel player)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
        PlayerBar.BindingContext = player;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.InitializeCommand.Execute(null);
    }
}
