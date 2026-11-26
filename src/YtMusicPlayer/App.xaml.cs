using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Downloads;
using YtMusicPlayer.Core.Playback;
using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.Messages;
using YtMusicPlayer.Services;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer;

public partial class App : Application
{
    private readonly IServiceProvider _services;
    private readonly LibrarySyncService _sync;
    private readonly PlaybackSessionRecorder _sessions;

    // App is created by the DI container (UseMauiApp<App>), so it can receive dependencies.
    public App(
        IServiceProvider services,
        PlayerViewModel player,
        TrackMenu trackMenu,
        SidebarViewModel sidebar,
        LibrarySyncService sync,
        PlaybackSessionRecorder sessions,
        DownloadManager downloads,
        PlaylistMenu playlistMenu,
        PlaybackEnhancements enhancements,
        SmartCacheScheduler smartCache)
    {
        _services = services;
        _sync = sync;
        _sessions = sessions;
        InitializeComponent();
        UserAppTheme = AppTheme.Dark;

        // App-wide objects used by shared templates and the app layout:
        // "Player" tells every track row which track is playing and feeds the player bar,
        // "TrackMenu" is the "..." menu, "Sidebar" feeds the desktop sidebar.
        Resources["Player"] = player;
        Resources["TrackMenu"] = trackMenu;
        Resources["PlaylistMenu"] = playlistMenu;
        Resources["Sidebar"] = sidebar;

        // Library sync runs in the background for the whole app lifetime (the database exists by now).
        _sync.LibraryUpdated += OnLibrarySynced;
        _sync.Start();
        _sessions.Start();

        // Asking for it creates it: levelling and skipping then follow the player from the first track.
        ArgumentNullException.ThrowIfNull(enhancements);
        ArgumentNullException.ThrowIfNull(smartCache);

        // Which tracks are on the device: read once, so they play offline from the first track.
        _ = downloads.InitializeAsync();
        DownloadLocations.AnnounceToMediaLibrary(downloads);
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new AppShell()) { Title = "YtMusicPlayer" };

#if WINDOWS
        // On Windows closing the window ends the app, and MAUI does not dispose singletons then.
        // Without this the audio player and the progress timer keep running, and the process
        // lingers or exits with an error.
        // Not on Android: there the system destroys the window (Back, low memory, settings change)
        // while the process lives on, and the next start builds a new window on the SAME services.
        // Disposing them here left a stopped player, sync and progress timer behind, which made
        // the app hang after it was reopened and crash on the next track.
        window.Destroying += (_, _) => ShutDown();
#endif

        // Back in the app: fetch what changed on other devices. Leaving it (a phone may then stop the
        // app at any time): send this device's changes right away.
        window.Resumed += (_, _) => _sync.RequestSync();
        window.Stopped += (_, _) => _ = SaveAndSyncAsync();
        return window;
    }

    // The position at the moment the app is left, so another device can continue from there.
    private async Task SaveAndSyncAsync()
    {
        try
        {
            await _sessions.SaveAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"[App] Saving the playback session failed: {ex}");
        }

        await _sync.SyncAsync();
    }

    // Sync raises this on a background thread; the UI is updated on the main thread.
    private void OnLibrarySynced(object? sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(() =>
    {
        WeakReferenceMessenger.Default.Send(new PlaylistsChangedMessage());
        WeakReferenceMessenger.Default.Send(new LibrarySyncedMessage());
    });

#if WINDOWS
    private void ShutDown()
    {
        _sync.LibraryUpdated -= OnLibrarySynced;
        _sync.Dispose();
        _sessions.Dispose();
        _services.GetRequiredService<PlayerViewModel>().Dispose();
        _services.GetRequiredService<PlayerService>().Dispose();
        if (_services.GetRequiredService<IAudioPlayer>() is IDisposable audioPlayer)
        {
            audioPlayer.Dispose();
        }
    }
#endif
}
