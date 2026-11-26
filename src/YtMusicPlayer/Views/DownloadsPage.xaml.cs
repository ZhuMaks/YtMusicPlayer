using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

/// <summary>Tracks downloaded to this device. Opened from the library and from Settings.</summary>
public partial class DownloadsPage : ContentPage
{
    /// <summary>Shell route of this page (registered in AppShell).</summary>
    public const string Route = "downloads";

    private readonly DownloadsViewModel _viewModel;

    public DownloadsPage(DownloadsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.ActivateAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.Deactivate();
    }
}
