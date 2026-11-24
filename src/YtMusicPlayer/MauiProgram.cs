using CommunityToolkit.Maui;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.LifecycleEvents;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Playback;
using YtMusicPlayer.Core.Recommendations;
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
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

#if ANDROID
        // Foreground service = background playback + media notification on Android.
        builder.UseMauiCommunityToolkitMediaElement(isAndroidForegroundServiceEnabled: true);
#endif

#if WINDOWS
        // Keyboard shortcuts need the native window, which exists only after it is created.
        builder.ConfigureLifecycleEvents(events => events.AddWindows(windows => windows.OnWindowCreated(window =>
        {
            var player = IPlatformApplication.Current!.Services.GetRequiredService<PlayerService>();
            window.Activated += (_, _) => AttachShortcutsOnce(window, player);
        })));
#endif

        RegisterServices(builder.Services);
        RegisterViewModels(builder.Services);
        RegisterViews(builder.Services);

#if DEBUG
        builder.Logging.AddDebug();
#endif

        var app = builder.Build();

        // Create the library database file and tables on first launch.
        app.Services.EnsureLibraryDatabaseCreated();

        return app;
    }

#if WINDOWS
    private static readonly HashSet<Microsoft.UI.Xaml.Window> s_windowsWithShortcuts = [];

    // Window content is set after creation, so the shortcuts are attached on first activation.
    private static void AttachShortcutsOnce(Microsoft.UI.Xaml.Window window, PlayerService player)
    {
        if (window.Content is not null && s_windowsWithShortcuts.Add(window))
        {
            Platforms.Windows.KeyboardShortcuts.Attach(window, player);
        }
    }
#endif

    // Singleton: one shared instance for the whole app lifetime.
    private static void RegisterServices(IServiceCollection services)
    {
        // The system clock behind an abstraction, so time-based logic can be tested.
        services.AddSingleton(TimeProvider.System);

        services.AddYouTubeServices();

        // Google sign-in + YouTube playlists. The platform pieces (secure token storage and
        // the system browser) are implemented here in the app and handed to the library.
        services.AddSingleton<ITokenStore, SecureStorageTokenStore>();
        services.AddSingleton<IExternalBrowser, LauncherExternalBrowser>();
        services.AddGoogleAccountServices(GoogleClientSecretsLoader.Load());
        services.AddSingleton<INavigationService, ShellNavigationService>();
        services.AddLibraryDatabase(Path.Combine(FileSystem.AppDataDirectory, "library.db3"));

        services.AddSingleton(_ => new PlaybackQueue());

        // Each platform gets its own audio output behind the same IAudioPlayer interface.
#if WINDOWS
        services.AddSingleton<IAudioPlayer, WindowsAudioPlayer>();
#else
        services.AddSingleton<IAudioPlayer, MediaElementAudioPlayer>();
#endif
        services.AddSingleton<PlayerService>();
        services.AddSingleton<AutoplayService>();
        services.AddSingleton<RecommendationEngine>();
    }

    // PlayerViewModel is shared by every page; SearchViewModel keeps results while switching tabs.
    private static void RegisterViewModels(IServiceCollection services)
    {
        services.AddSingleton<PlayerViewModel>();
        services.AddSingleton<HomeViewModel>();
        services.AddSingleton<SearchViewModel>();
        services.AddTransient<LibraryViewModel>();
        services.AddSingleton<AccountViewModel>();
        services.AddTransient<PlaylistViewModel>();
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
    }
}
