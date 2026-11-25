using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

/// <summary>Settings: language, sync, playback, history, about. Opened from the sidebar / Account page.</summary>
public partial class SettingsPage : ContentPage
{
    /// <summary>Shell route of this page (registered in AppShell).</summary>
    public const string Route = "settings";

    private readonly SettingsViewModel _viewModel;

    public SettingsPage(SettingsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.Activate();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.Deactivate();
    }
}
