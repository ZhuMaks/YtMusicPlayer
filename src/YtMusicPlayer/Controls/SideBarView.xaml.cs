namespace YtMusicPlayer.Controls;

/// <summary>
/// Desktop sidebar (see the XAML comment). The playlist part is MVVM (SidebarViewModel);
/// the navigation part only reads Shell's state and navigates, so it lives in code-behind.
/// </summary>
public partial class SideBarView : ContentView
{
    private Page? _page;

    public SideBarView()
    {
        InitializeComponent();
        Loaded += OnLoaded;

        // Each page has its own sidebar (the layout template is applied per page), but they all
        // show one app-wide SidebarViewModel. Detaching on unload keeps that long-lived object
        // from holding pages that Shell has already thrown away.
        Unloaded += (_, _) => BindingContext = null;
    }

    // Shell reuses pages, so the bar refreshes every time its page appears, not only once.
    private void OnLoaded(object? sender, EventArgs e)
    {
        BindingContext = Application.Current?.Resources["Sidebar"];

        if (_page is null)
        {
            Element? parent = Parent;
            while (parent is not null and not Page)
            {
                parent = parent.Parent;
            }

            _page = parent as Page;
            if (_page is not null)
            {
                _page.Appearing += (_, _) => Refresh();
            }
        }

        Refresh();
    }

    private void Refresh()
    {
        if (Shell.Current is not { } shell)
        {
            return;
        }

        // "Back" is always there (nothing jumps), but only active when there is a page to go back to.
        BackButton.IsEnabled = shell.Navigation.NavigationStack.Count > 1;

        // The location looks like "//home/playlist": its first segment is the section.
        var section = shell.CurrentState.Location.OriginalString.TrimStart('/').Split('/')[0];
        foreach (var (button, route) in new[] { (HomeTab, "home"), (SearchTab, "search"), (LibraryTab, "library"), (AccountTab, "account") })
        {
            button.Style = (Style)Resources[route == section ? "ActiveNavItem" : "NavItem"];
        }
    }

    private async void OnBackClicked(object? sender, EventArgs e)
    {
        if (Shell.Current is { } shell && shell.Navigation.NavigationStack.Count > 1)
        {
            await shell.GoToAsync("..");
        }
    }

    // An absolute route ("//home") opens the section at its start page, closing pages opened inside
    // it - so clicking the section you are in brings you back to its start.
    private async void OnSectionClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: string route } && Shell.Current is { } shell)
        {
            await shell.GoToAsync($"//{route}", animate: false);
        }
    }
}
