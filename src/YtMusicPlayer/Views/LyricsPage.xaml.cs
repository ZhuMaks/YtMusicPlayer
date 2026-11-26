using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

/// <summary>Lyrics of the playing track. Opened from Now playing.</summary>
public partial class LyricsPage : ContentPage
{
    /// <summary>Shell route of this page (registered in AppShell).</summary>
    public const string Route = "lyrics";

    private readonly LyricsViewModel _viewModel;

    public LyricsPage(LyricsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.CurrentLineChanged += OnCurrentLineChanged;
        _viewModel.Activate();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.CurrentLineChanged -= OnCurrentLineChanged;
        _viewModel.Deactivate();
    }

    // Scrolling is a view concern: the view model only says which line is current.
    private void OnCurrentLineChanged(object? sender, int index) =>
        LinesView.ScrollTo(index, position: ScrollToPosition.Center, animate: true);
}
