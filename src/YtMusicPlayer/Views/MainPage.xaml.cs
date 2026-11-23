using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

public partial class MainPage : ContentPage
{
    // The ViewModel is injected by the DI container (see MauiProgram).
    public MainPage(MainViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
