using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Playback;
using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.Messages;
using YtMusicPlayer.Services;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer;

public partial class App : Application
{
    private readonly IServiceProvider _services;
    private readonly PlayerViewModel _player;
    private readonly LibrarySyncService _sync;

    // App is created by the DI container (UseMauiApp<App>), so it can receive dependencies.
    public App(IServiceProvider services, PlayerViewModel player, TrackMenu trackMenu, SidebarViewModel sidebar, LibrarySyncService sync)
    {
        _services = services;
        _player = player;
        _sync = sync;
        InitializeComponent();
        UserAppTheme = AppTheme.Dark;

        // App-wide objects used by shared templates and the app layout:
        // "Player" tells every track row which track is playing and feeds the player bar,
        // "TrackMenu" is the "..." menu, "Sidebar" feeds the desktop sidebar.
        Resources["Player"] = player;
        Resources["TrackMenu"] = trackMenu;
        Resources["Sidebar"] = sidebar;

        // Library sync runs in the background for the whole app lifetime (the database exists by now).
        _sync.LibraryUpdated += OnLibrarySynced;
        _sync.Start();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new AppShell()) { Title = "YtMusicPlayer" };

        // MAUI does not dispose singletons when the window closes. Without this the audio player
        // and the progress timer keep running, and the process lingers or exits with an error.
        window.Destroying += (_, _) => ShutDown();

        // Back in the app: fetch what changed on other devices. Leaving it (a phone may then stop the
        // app at any time): send this device's changes right away.
        window.Resumed += (_, _) => _sync.RequestSync();
        window.Stopped += (_, _) => _ = _sync.SyncAsync();
        return window;
    }

    // Sync raises this on a background thread; the UI is updated on the main thread.
    private void OnLibrarySynced(object? sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(() =>
    {
        WeakReferenceMessenger.Default.Send(new PlaylistsChangedMessage());
        _ = _player.RefreshLikeAsync();
    });

    private void ShutDown()
    {
        _sync.LibraryUpdated -= OnLibrarySynced;
        _sync.Dispose();
        _services.GetRequiredService<PlayerViewModel>().Dispose();
        _services.GetRequiredService<PlayerService>().Dispose();
        if (_services.GetRequiredService<IAudioPlayer>() is IDisposable audioPlayer)
        {
            audioPlayer.Dispose();
        }
    }
}
