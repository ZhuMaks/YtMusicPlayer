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
        SmartCacheScheduler smartCache,
        ViewCounts viewCounts)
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
        Resources["ViewCounts"] = viewCounts;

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

        // A newer version published on GitHub is offered once a day (fixes for YouTube changes).
        _ = services.GetRequiredService<UpdateNotifier>().CheckOnStartAsync();

        // The weekly automatic backup of the library, a minute after start (if one is due).
        _ = services.GetRequiredService<BackupService>().StartAsync();

        // Diagnostics (if turned on in Settings) measure from the start, not from opening Settings.
        services.GetRequiredService<StallMonitor>();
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
        // Closing the window must end the app. A dispose below can block (the system media player
        // waits for the UI thread that is closing), and then the process lingered with no window,
        // holding its files. The watchdog starts first, on its own thread, so it runs whatever happens.
        var watchdog = new Thread(() =>
        {
            Thread.Sleep(TimeSpan.FromSeconds(2));
            ShutdownLog.Write("watchdog: exit");
            var exit = new Thread(() => Environment.Exit(0)) { IsBackground = true };
            exit.Start();

            // Environment.Exit waits for exit handlers; if even that hangs, the process is ended outright.
            Thread.Sleep(TimeSpan.FromSeconds(3));
            ShutdownLog.Write("watchdog: kill");
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        })
        { IsBackground = true, Name = "Shutdown watchdog" };
        watchdog.Start();

        ShutdownLog.Start();
        Step("sync", () =>
        {
            _sync.LibraryUpdated -= OnLibrarySynced;
            _sync.Dispose();
        });
        Step("sessions", _sessions.Dispose);
        Step("player view model", _services.GetRequiredService<PlayerViewModel>().Dispose);
        Step("player service", _services.GetRequiredService<PlayerService>().Dispose);
        Step("audio player", () => (_services.GetRequiredService<IAudioPlayer>() as IDisposable)?.Dispose());
        Step("fades", _services.GetRequiredService<FadeController>().Dispose);
        Step("smart cache", _services.GetRequiredService<SmartCacheScheduler>().Dispose);
        Step("downloads", _services.GetRequiredService<DownloadManager>().Dispose);
        Step("loudness", _services.GetRequiredService<LoudnessLeveler>().Dispose);
        Step("sleep timer", _services.GetRequiredService<SleepTimer>().Dispose);
        ShutdownLog.Write("done");
    }

    // One failing dispose must not stop the others.
    private static void Step(string name, Action dispose)
    {
        ShutdownLog.Write(name);
        try
        {
            dispose();
        }
        catch (Exception ex)
        {
            ShutdownLog.Write($"{name} failed: {ex.GetType().Name}: {ex.Message}");
        }
    }
#endif
}
