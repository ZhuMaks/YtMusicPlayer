using System.ComponentModel;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.ViewModels;
using YtMusicPlayer.Views;

namespace YtMusicPlayer.Controls;

/// <summary>
/// Desktop sidebar (see the XAML comment). Playlists and the expanded/collapsed state are MVVM
/// (SidebarViewModel); highlighting the open section only reads Shell's state, so it lives here.
/// </summary>
public partial class SideBarView : ContentView
{
    /// <summary>Width of the expanded sidebar; AppFrame gives its column this width.</summary>
    internal const double ExpandedWidth = 240;

    /// <summary>Width of the collapsed sidebar (icons only).</summary>
    internal const double CollapsedWidth = 72;

    private readonly (Button Button, string Route, string Text)[] _sections;
    private readonly SidebarViewModel? _viewModel;
    private Page? _page;

    public SideBarView()
    {
        InitializeComponent();

        // The names are kept here so the collapsed sidebar can hide them and bring them back.
        _sections =
        [
            (HomeTab, "home", HomeTab.Text),
            (SearchTab, "search", SearchTab.Text),
            (LibraryTab, "library", LibraryTab.Text),
            (AccountTab, "account", AccountTab.Text),
            (SettingsTab, SettingsPage.Route, SettingsTab.Text),
        ];

        // Each page has its own sidebar (AppFrame), all showing one app-wide SidebarViewModel.
        // Bindings hold it weakly; only the PropertyChanged handler below is attached/detached.
        _viewModel = Application.Current?.Resources["Sidebar"] as SidebarViewModel;
        BindingContext = _viewModel;

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged; // never twice
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        // Shell reuses pages, so the highlight refreshes every time the page appears.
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

        ApplyExpanded();
        Refresh();
    }

    // A plain event handler is a strong reference: detached so the long-lived view model does not
    // keep pages alive that Shell has already thrown away.
    private void OnUnloaded(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SidebarViewModel.IsShownExpanded))
        {
            ApplyExpanded();
        }
    }

    // Collapsed: a narrow strip of icons (names become tooltips), playlists hidden.
    // The width itself is the column width AppFrame gives the sidebar.
    private void ApplyExpanded()
    {
        var expanded = _viewModel?.IsShownExpanded ?? true;

        AppName.IsVisible = expanded;
        PlaylistsCaption.IsVisible = expanded;
        PlaylistList.IsVisible = expanded;

        foreach (var (button, _, text) in _sections)
        {
            ShowText(button, text, expanded);
        }

        ShowText(NewPlaylistButton, AppResources.Common_NewPlaylist, expanded);
    }

    // Without text the icon must sit exactly in the middle: no padding, no icon-to-text gap.
    private static void ShowText(Button button, string text, bool show)
    {
        button.Text = show ? text : string.Empty;
        if (show)
        {
            button.ClearValue(ToolTipProperties.TextProperty);
        }
        else
        {
            ToolTipProperties.SetText(button, text);
        }

        button.Padding = show ? new Thickness(14, 0) : new Thickness(0);
        button.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, show ? 12 : 0);
    }

    private void Refresh()
    {
        if (Shell.Current is not { } shell)
        {
            return;
        }

        // The location looks like "//home/playlist": its first segment is the section.
        // Settings is opened on top of any section ("//home/settings") and highlights itself.
        var segments = shell.CurrentState.Location.OriginalString.TrimStart('/').Split('/');
        var section = segments[^1] == SettingsPage.Route ? SettingsPage.Route : segments[0];
        foreach (var (button, route, _) in _sections)
        {
            button.Style = (Style)Resources[route == section ? "ActiveNavItem" : "NavItem"];
        }
    }

    // An absolute route ("//home") opens the section at its start page, closing pages opened inside
    // it - so clicking the section you are in brings you back to its start.
    // Settings is not a section: it is pushed on top of the current one (once).
    private async void OnSectionClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string route } || Shell.Current is not { } shell)
        {
            return;
        }

        if (route == SettingsPage.Route)
        {
            if (shell.CurrentPage is not SettingsPage)
            {
                await shell.GoToAsync(SettingsPage.Route);
            }
        }
        else
        {
            await shell.GoToAsync($"//{route}", animate: false);
        }
    }
}
