using YtMusicPlayer.Controls;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Services;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

public partial class HomePage : ContentPage
{
    private readonly HomeViewModel _viewModel;

    // Windows: shelves off screen wait while the page is away (see ShelfParking).
    private readonly ShelfParking? _parking;
    private bool _waitsForFeed;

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

        if (DeviceInfo.Platform == DevicePlatform.WinUI)
        {
            _parking = new ShelfParking(PageScroll);

            // At start only the top shelves get the saved feed at once, the rest follow it.
            _parking.Park();
            _waitsForFeed = true;
            _viewModel.FeedApplied += OnFeedApplied;

            // Without a saved feed and offline no feed comes: the shelves that do have items
            // (listen again, own playlists) are shown anyway.
            Dispatcher.DispatchDelayed(TimeSpan.FromSeconds(4), () => OnFeedApplied(this, EventArgs.Empty));
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.AppearingCommand.Execute(null);

        // Back from another tab: the visible shelves are built with the page, the rest one by one.
        if (_parking is not null && !_waitsForFeed)
        {
            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(50), _parking.Restore);
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();

        // A moment later, when the next page is already on screen.
        if (_parking is not null)
        {
            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(400), () =>
            {
                if (!IsVisibleOnScreen)
                {
                    _parking.Park();
                }
            });
        }
    }

    // Shell keeps the page object; Window is set only while it is part of the window.
    private bool IsVisibleOnScreen => Window is not null && Handler is not null && IsLoaded;

    private void OnFeedApplied(object? sender, EventArgs e)
    {
        if (!_waitsForFeed || _parking is null)
        {
            return;
        }

        // After the frame with the top shelves.
        _waitsForFeed = false;
        _viewModel.FeedApplied -= OnFeedApplied;
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), _parking.Restore);
    }
}
