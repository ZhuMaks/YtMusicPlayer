using YtMusicPlayer.Services;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

public partial class MainPage : ContentPage
{
    // The ViewModel and the player are injected by the DI container (see MauiProgram).
    public MainPage(MainViewModel viewModel, MediaElementAudioPlayer player)
    {
        InitializeComponent();
        BindingContext = viewModel;

        // MediaElement plays only when it is part of the visual tree.
        PlayerHost.Content = player.View;
    }
}
