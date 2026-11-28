using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Messages;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Views;

public partial class SearchPage : ContentPage, IRecipient<FocusSearchMessage>
{
    // Dependencies are injected by the DI container (see MauiProgram).
    public SearchPage(SearchViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;

        // Ctrl+F (Windows): the page is opened by the shortcut, then the cursor goes into the box.
        WeakReferenceMessenger.Default.Register(this);
    }

    public void Receive(FocusSearchMessage message) =>
        // After the page is on screen: a view that is not shown yet cannot take the focus.
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), () => SearchBox.Focus());
}
