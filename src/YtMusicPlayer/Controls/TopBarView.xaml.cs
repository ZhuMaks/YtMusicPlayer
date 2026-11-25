namespace YtMusicPlayer.Controls;

/// <summary>
/// Desktop top bar (see the XAML comment). Pure view logic, so it lives in code-behind:
/// it only reads Shell's navigation state and navigates.
/// </summary>
public partial class TopBarView : ContentView
{
    private Page? _page;

    public TopBarView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    // Shell reuses pages, so the bar refreshes every time its page appears, not only once.
    private void OnLoaded(object? sender, EventArgs e)
    {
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

        // "Back" only when there is a page to go back to inside the current section.
        BackButton.IsVisible = shell.Navigation.NavigationStack.Count > 1;

        // The location looks like "//home/playlist": its first segment is the section.
        var section = shell.CurrentState.Location.OriginalString.TrimStart('/').Split('/')[0];
        foreach (var (tab, route) in new[] { (HomeTab, "home"), (SearchTab, "search"), (LibraryTab, "library"), (AccountTab, "account") })
        {
            tab.Style = (Style)Resources[route == section ? "ActiveTabPill" : "TabPill"];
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
    private async void OnTabClicked(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: string route } && Shell.Current is { } shell)
        {
            await shell.GoToAsync($"//{route}", animate: false);
        }
    }
}
