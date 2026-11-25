using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

public partial class SearchPage : ContentPage
{
    // Dependencies are injected by the DI container (see MauiProgram).
    public SearchPage(SearchViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
