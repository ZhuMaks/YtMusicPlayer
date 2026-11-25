using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Services;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

public partial class HomePage : ContentPage
{
    private readonly HomeViewModel _viewModel;

    public HomePage(HomeViewModel viewModel, IAudioPlayer audioPlayer)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;

        // MediaElement (Android) plays only while it is in the visual tree. The home page is the
        // first tab: Shell creates it at startup and keeps it for the whole session, so it hosts
        // the (invisible) player view. Windows needs no view.
        if (audioPlayer is MediaElementAudioPlayer mediaElementPlayer)
        {
            // The view is app-wide; after a language change the Shell builds a new home page,
            // so take the view out of the old one first (a view can have only one parent).
            if (mediaElementPlayer.View.Parent is Layout oldParent)
            {
                oldParent.Remove(mediaElementPlayer.View);
            }

            mediaElementPlayer.View.HorizontalOptions = LayoutOptions.Start;
            mediaElementPlayer.View.VerticalOptions = LayoutOptions.Start;
            RootGrid.Add(mediaElementPlayer.View);
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.AppearingCommand.Execute(null);
    }
}
