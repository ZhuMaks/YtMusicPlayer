using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

/// <summary>The full listening history. Opened from the library.</summary>
public partial class HistoryPage : ContentPage
{
    /// <summary>Shell route of this page (registered in AppShell).</summary>
    public const string Route = "history";

    private readonly HistoryViewModel _viewModel;

    public HistoryPage(HistoryViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    // Fresh every time: something new may have been played since.
    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.ReloadCommand.Execute(null);
    }
}
