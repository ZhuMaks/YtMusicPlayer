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

#if WINDOWS
        // ↑ / ↓ move through the suggestions, Esc closes them (on Windows the box is a WinUI AutoSuggestBox).
        SearchBox.HandlerChanged += (_, _) =>
        {
            if (SearchBox.Handler?.PlatformView is Microsoft.UI.Xaml.UIElement box)
            {
                box.PreviewKeyDown -= OnSearchKeyDown;
                box.PreviewKeyDown += OnSearchKeyDown;
            }
        };
#endif
    }

#if WINDOWS
    private void OnSearchKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (BindingContext is not SearchViewModel vm)
        {
            return;
        }

        e.Handled = e.Key switch
        {
            global::Windows.System.VirtualKey.Down => vm.MoveSuggestion(1),
            global::Windows.System.VirtualKey.Up => vm.MoveSuggestion(-1),
            global::Windows.System.VirtualKey.Escape => vm.CloseSuggestions(),
            _ => false,
        };
    }
#endif

    public void Receive(FocusSearchMessage message) =>
        // After the page is on screen: a view that is not shown yet cannot take the focus.
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), () => SearchBox.Focus());
}
