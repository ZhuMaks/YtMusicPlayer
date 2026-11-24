using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Services;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

public partial class MainPage : ContentPage
{
    // The ViewModel and the player are injected by the DI container (see MauiProgram).
    public MainPage(MainViewModel viewModel, IAudioPlayer player)
    {
        InitializeComponent();
        BindingContext = viewModel;

        // MediaElement (Android) plays only when it is part of the visual tree.
        // The Windows player needs no view, so nothing is added there.
        if (player is MediaElementAudioPlayer mediaElementPlayer)
        {
            // Kept 1x1 in the top-left corner; it plays audio only, so nothing is visible.
            mediaElementPlayer.View.HorizontalOptions = LayoutOptions.Start;
            mediaElementPlayer.View.VerticalOptions = LayoutOptions.Start;
            RootGrid.Add(mediaElementPlayer.View);
        }
    }
}
