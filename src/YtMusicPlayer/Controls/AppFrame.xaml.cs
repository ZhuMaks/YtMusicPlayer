using System.ComponentModel;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Controls;

/// <summary>
/// The frame around every page (see the XAML comment). <see cref="Body"/> is the page's own
/// content; [ContentProperty] makes whatever is written inside &lt;AppFrame&gt; in XAML go there.
/// </summary>
[ContentProperty(nameof(Body))]
public partial class AppFrame : Grid
{
    public static readonly BindableProperty BodyProperty = BindableProperty.Create(
        nameof(Body), typeof(View), typeof(AppFrame), propertyChanged: OnBodyChanged);

    // Below this width the sidebar shows only icons.
    private const double NarrowWindowWidth = 900;

    private readonly SidebarViewModel? _sidebar;
    private Page? _page;
    private bool _wasNarrow;

    public AppFrame()
    {
        InitializeComponent();
        _sidebar = Application.Current?.Resources["Sidebar"] as SidebarViewModel;
        UpdateSidebarColumn();

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>
    /// Whether the player bar is shown (default). The phone's Now playing page turns it off: it is a
    /// full player itself, and a second progress line moving below it is just noise.
    /// </summary>
    public static readonly BindableProperty ShowPlayerBarProperty = BindableProperty.Create(
        nameof(ShowPlayerBar), typeof(bool), typeof(AppFrame), true);

    public bool ShowPlayerBar
    {
        get => (bool)GetValue(ShowPlayerBarProperty);
        set => SetValue(ShowPlayerBarProperty, value);
    }

    public View? Body
    {
        get => (View?)GetValue(BodyProperty);
        set => SetValue(BodyProperty, value);
    }

    private static void OnBodyChanged(BindableObject bindable, object? oldValue, object? newValue)
    {
        var area = ((AppFrame)bindable).ContentArea;
        if (oldValue is View oldBody)
        {
            area.Remove(oldBody);
        }

        if (newValue is View body)
        {
            area.Add(body, column: 0, row: 1);
        }
    }

    // The frame is the page's content: once it is set, the frame follows the page's appearing.
    protected override void OnParentSet()
    {
        base.OnParentSet();
        if (_page is null && Parent is Page page)
        {
            _page = page;
            _page.Appearing += OnPageAppearing;

            // Shell draws its own back arrow in the window title bar; ours is enough on Windows.
            if (DeviceInfo.Platform == DevicePlatform.WinUI)
            {
                Shell.SetBackButtonBehavior(page, new BackButtonBehavior { IsVisible = false });
            }
        }
    }

    // The page comes on screen: the app-wide sidebar and player bar move into this frame.
    // (Appearing comes before the page is laid out, so they arrive with it, not a frame later.)
    private void OnPageAppearing(object? sender, EventArgs e)
    {
        if (DeviceInfo.Platform == DevicePlatform.WinUI)
        {
            var sidebar = SharedChrome.Sidebar;
            SharedChrome.MoveTo(sidebar, this, column: 0, row: 0);
            sidebar.Refresh();
        }

        if (ShowPlayerBar)
        {
            SharedChrome.MoveTo(SharedChrome.PlayerBar, this, column: 0, row: 1, columnSpan: 2);
        }

        RefreshBackButton();
    }

    private void OnLoaded(object? sender, EventArgs e)
    {
        if (_sidebar is not null)
        {
            _sidebar.PropertyChanged -= OnSidebarPropertyChanged; // never twice
            _sidebar.PropertyChanged += OnSidebarPropertyChanged;
        }

        UpdateSidebarColumn();
        RefreshBackButton();
    }

    // Narrow window (snapped to half a small screen): the sidebar shrinks to icons on its own.
    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (DeviceInfo.Platform == DevicePlatform.WinUI && _sidebar is not null && width > 0)
        {
            var narrow = width < NarrowWindowWidth;
            if (narrow != _wasNarrow)
            {
                _wasNarrow = narrow;
                _sidebar.IsNarrowWindow = narrow;
            }
        }
    }

    // A plain event handler is a strong reference: detached so the app-wide view model does not
    // keep pages alive that Shell has already thrown away.
    private void OnUnloaded(object? sender, EventArgs e)
    {
        if (_sidebar is not null)
        {
            _sidebar.PropertyChanged -= OnSidebarPropertyChanged;
        }
    }

    private void OnSidebarPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SidebarViewModel.IsShownExpanded))
        {
            UpdateSidebarColumn();
        }
    }

    // The sidebar exists on Windows only; Android navigates with Shell's tab bar.
    private void UpdateSidebarColumn()
    {
        double width = 0;
        if (DeviceInfo.Platform == DevicePlatform.WinUI)
        {
            width = _sidebar?.IsShownExpanded ?? true ? SideBarView.ExpandedWidth : SideBarView.CollapsedWidth;
        }

        ColumnDefinitions[0].Width = new GridLength(width);
    }

    private void RefreshBackButton() =>
        // On Android the system back button and Shell's navigation bar do this job.
        BackButton.IsVisible = DeviceInfo.Platform == DevicePlatform.WinUI
            && Shell.Current?.Navigation.NavigationStack.Count > 1;

    private async void OnBackClicked(object? sender, EventArgs e)
    {
        if (Shell.Current is { } shell && shell.Navigation.NavigationStack.Count > 1)
        {
            await shell.GoToAsync("..");
        }
    }
}
