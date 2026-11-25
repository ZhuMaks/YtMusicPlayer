using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

/// <summary>Settings: language, playback, history, about. Opened from the sidebar / Account page.</summary>
public partial class SettingsPage : ContentPage
{
    /// <summary>Shell route of this page (registered in AppShell).</summary>
    public const string Route = "settings";

    public SettingsPage(SettingsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
