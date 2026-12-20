using YtMusicPlayer.YouTube.Updates;
using YtMusicPlayer.Core.Updates;
using CommunityToolkit.Maui;
using CommunityToolkit.Maui.Media;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.LifecycleEvents;
using Microsoft.Extensions.DependencyInjection.Extensions;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Downloads;
using YtMusicPlayer.Core.Playback;
using YtMusicPlayer.Core.Recommendations;
using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.Data;
using YtMusicPlayer.Services;
using YtMusicPlayer.ViewModels;
using YtMusicPlayer.Views;
using YtMusicPlayer.YouTube;
using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer;

/// <summary>
/// Composition root: the single place where the app is configured and all
/// dependencies are registered in the DI container.
/// </summary>
public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        // First of all: an error during start-up is worth a report too.
        CrashReporter.Install();

        // Before anything creates a view model or a page: their texts are read in this language.
        LanguageService.ApplySavedLanguage();

        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>().UseMauiCommunityToolkit();

        // Lists and pages report scrolling, so on-screen updates can wait for a quiet moment.
        ScrollActivity.Register();

#if ANDROID
        // Foreground service = background playback + media notification on Android.
        builder.UseMauiCommunityToolkitMediaElement(isAndroidForegroundServiceEnabled: true);

        // Writes down what floods the main thread before Android closes the app as not responding.
        MainThreadWatchdog.Start();

        // Shelves inside the scrolling home page cost less while it scrolls (see the class).
        ShelfTuning.Register();
        TvRemote.Register();

        // Tapping the open tab again returns to its first page (see Platforms/Android/AppShellRenderer.cs).
        builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Shell, AppShellRenderer>());
#endif

#if WINDOWS
        // The mouse wheel scrolls the page over horizontal shelves (see the class).
        YtMusicPlayer.WinUI.ShelfWheelScrolling.Register();

        // Lists build only what is on screen and a little around it (see the class).
        YtMusicPlayer.WinUI.ListRealization.Register();

        // Keyboard shortcuts need the native window, which exists only after it is created.
        builder.ConfigureLifecycleEvents(events => events.AddWindows(windows => windows.OnWindowCreated(window =>
        {
            var player = IPlatformApplication.Current!.Services.GetRequiredService<PlayerService>();

            // Window content is set after creation, so attach on the first activation and then
            // unsubscribe: Activated also fires while the window is closing, when it can no longer be touched.
            void OnActivated(object sender, Microsoft.UI.Xaml.WindowActivatedEventArgs e)
            {
                if (window.Content is null)
                {
                    return;
                }

                window.Activated -= OnActivated;
                Platforms.Windows.KeyboardShortcuts.Attach(window, player, IPlatformApplication.Current!.Services.GetRequiredService<PlayerViewModel>());
                Platforms.Windows.ContextMenu.Attach(window);
            }

            window.Activated += OnActivated;
        })));
#endif

        RegisterServices(builder.Services);
        RegisterViewModels(builder.Services);
        RegisterViews(builder.Services);

#if DEBUG
        builder.Logging.AddDebug();
#endif

        // EF Core logs every SQL command at Information level: keep only its warnings and errors.
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);

        var app = builder.Build();

        // Create the library database file and tables on first launch.
        app.Services.EnsureLibraryDatabaseCreated();

        return app;
    }

    // Singleton: one shared instance for the whole app lifetime.
    private static void RegisterServices(IServiceCollection services)
    {
        // The system clock behind an abstraction, so time-based logic can be tested.
        services.AddSingleton(TimeProvider.System);

        services.AddYouTubeServices(FileSystem.AppDataDirectory);

        // Google sign-in + YouTube playlists. The platform pieces (secure token storage and
        // the system browser) are implemented here in the app and handed to the library.
        services.AddSingleton<ITokenStore, SecureStorageTokenStore>();
        services.AddSingleton<IExternalBrowser, LauncherExternalBrowser>();

        // How the Google sign-in page is shown: a loopback port on desktop, a browser tab with a
        // custom URI scheme on Android (Google allows loopback redirects for desktop clients only).
#if ANDROID
        services.AddSingleton<IAuthorizationBroker, WebAuthenticatorBroker>();
#else
        services.AddSingleton<IAuthorizationBroker>(sp => new LoopbackAuthorizationBroker(sp.GetRequiredService<IExternalBrowser>()));
#endif
        // The Google project to sign in through: one set up on this device (invite code / own
        // project), else the one built into a developer build, else none (see GoogleClientSetup).
        services.AddGoogleAccountServices(GoogleClientSetup.Initial.Secrets);
        services.AddSingleton<GoogleClientSetup>();
        services.AddSingleton<INavigationService, ShellNavigationService>();
        services.AddSingleton<IDialogService, ShellDialogService>();
        services.AddSingleton<ILanguageService, LanguageService>();
        services.AddSingleton<TrackMenu>();
        services.AddSingleton<PlaylistMenu>();

        // The platform's speech recognition (voice search), behind the toolkit's interface.
        services.AddSingleton(SpeechToText.Default);
        services.AddLibraryDatabase(Path.Combine(FileSystem.AppDataDirectory, "library.db3"));

        services.AddSingleton(_ => new PlaybackQueue());

        // Each platform gets its own audio output behind the same IAudioPlayer interface.
#if WINDOWS
        services.AddSingleton<IAudioPlayer, WindowsAudioPlayer>();
        services.AddSingleton<ICastController, NoCastController>();
#elif ANDROID
        // The phone's own player, or a cast device (Chromecast, Android TV) while one is connected.
        services.AddSingleton<MediaElementAudioPlayer>();
        services.AddSingleton<YtMusicPlayer.Cast.CastController>();
        services.AddSingleton<ICastController>(sp => sp.GetRequiredService<YtMusicPlayer.Cast.CastController>());
        services.AddSingleton<IAudioPlayer, YtMusicPlayer.Cast.CastAudioPlayer>();
#else
        services.AddSingleton<IAudioPlayer, MediaElementAudioPlayer>();
        services.AddSingleton<ICastController, NoCastController>();
#endif
        services.AddSingleton<PlayerService>();
        services.AddSingleton<AutoplayService>();
        services.AddSingleton<SleepTimer>();
        services.AddSingleton<LoudnessLeveler>();
        services.AddSingleton<OffTopicSkipper>();
        services.AddSingleton<FadeController>();
        services.AddSingleton<PlaybackEnhancements>();
        services.AddSingleton<RecommendationEngine>();
        services.AddSingleton<DiscoveryShelfBuilder>();
        services.AddSingleton<CommunityPlaylistFinder>();
        services.AddSingleton<PlaylistOpener>();

        // Downloads: kept in the app's own folder (no storage permission needed, removed with the app).
        services.AddSingleton<AppDownloadConditions>();
        services.AddSingleton<IDownloadConditions>(sp => sp.GetRequiredService<AppDownloadConditions>());
        services.AddSingleton(sp => new DownloadManager(
            sp.GetRequiredService<ITrackDownloader>(),
            sp.GetRequiredService<IDownloadRepository>(),
            sp.GetRequiredService<IDownloadConditions>(),
            sp.GetRequiredService<TimeProvider>(),
            DownloadLocations.SavedOrDefault()));

        services.AddSingleton<SmartCache>();
        services.AddSingleton<SmartCacheScheduler>();

        // The player asks this resolver first: a downloaded track plays from its file (Decorator).
        services.Replace(ServiceDescriptor.Singleton<IAudioStreamResolver>(sp => new OfflineFirstStreamResolver(
            sp.GetRequiredService<YoutubeExplodeStreamResolver>(),
            sp.GetRequiredService<DownloadManager>())));

        // Library sync between devices (Core logic; local side from Data, cloud side from the Google project).
        services.AddSingleton<LibrarySyncService>();

        // Backups of the library: weekly automatic copies, and files the user saves or restores.
        services.AddSingleton<BackupService>();

        // "Continue on another device": this device's id and what it is playing.
        services.AddSingleton<IDeviceIdentity, DeviceIdentity>();
        services.AddSingleton<PlaybackSessionRecorder>();
    }

    // PlayerViewModel is shared by every page; SearchViewModel keeps results while switching tabs.
    private static void RegisterViewModels(IServiceCollection services)
    {
        services.AddSingleton<ViewCounts>();

        // New versions from the GitHub releases of the repository (see UpdateNotifier).
        services.AddSingleton<IReleaseSource>(_ => new GitHubReleaseSource(new HttpClient { Timeout = TimeSpan.FromSeconds(15) }, "ZhuMaks/YtMusicPlayer"));
        services.AddSingleton(sp => new UpdateChecker(sp.GetRequiredService<IReleaseSource>(), AppInfo.Current.Version));
        services.AddSingleton<UpdateNotifier>();

        // Diagnostics in Settings: measured freezes of the interface (off by default).
        services.AddSingleton<StallMonitor>();
        services.AddSingleton<PlayerViewModel>();
        services.AddSingleton<SidebarViewModel>();
        services.AddSingleton<HomeViewModel>();
        services.AddSingleton<SearchViewModel>();
        services.AddTransient<LibraryViewModel>();
        services.AddSingleton<AccountViewModel>();
        services.AddTransient<PlaylistViewModel>();

        // Transient: built with the page, so its texts (e.g. the language list) follow the language.
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<BackupViewModel>();
        services.AddTransient<GoogleSetupViewModel>();
        services.AddTransient<LyricsViewModel>();
        services.AddTransient<ArtistViewModel>();
        services.AddTransient<DownloadsViewModel>();
        services.AddTransient<HistoryViewModel>();
    }

    // Transient: Shell creates each tab's page once and keeps it.
    private static void RegisterViews(IServiceCollection services)
    {
        services.AddTransient<HomePage>();
        services.AddTransient<SearchPage>();
        services.AddTransient<LibraryPage>();
        services.AddTransient<AccountPage>();
        services.AddTransient<PlaylistPage>();
        services.AddTransient<QueuePage>();
        services.AddTransient<SettingsPage>();
        services.AddTransient<LyricsPage>();
        services.AddTransient<ArtistPage>();
        services.AddTransient<DownloadsPage>();
        services.AddTransient<HistoryPage>();
    }
}
