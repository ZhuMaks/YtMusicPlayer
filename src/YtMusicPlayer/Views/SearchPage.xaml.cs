using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Services;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

public partial class SearchPage : ContentPage
{
    // Dependencies are injected by the DI container (see MauiProgram).
    public SearchPage(SearchViewModel viewModel, PlayerViewModel player, IAudioPlayer audioPlayer)
    {
        InitializeComponent();
        BindingContext = viewModel;
        PlayerBar.BindingContext = player;

        // MediaElement (Android) plays only when it is in the visual tree. The search page is the
        // first tab and lives for the whole session, so it hosts it. Windows needs no view.
        if (audioPlayer is MediaElementAudioPlayer mediaElementPlayer)
        {
            mediaElementPlayer.View.HorizontalOptions = LayoutOptions.Start;
            mediaElementPlayer.View.VerticalOptions = LayoutOptions.Start;
            RootGrid.Add(mediaElementPlayer.View);
        }
    }
}
