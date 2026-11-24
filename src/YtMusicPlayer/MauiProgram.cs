using CommunityToolkit.Maui;
using Microsoft.Extensions.Logging;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Playback;
using YtMusicPlayer.Services;
using YtMusicPlayer.ViewModels;
using YtMusicPlayer.Views;
using YtMusicPlayer.YouTube;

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
        builder
            .UseMauiApp<App>()
            // Foreground service = background playback + media notification on Android.
            .UseMauiCommunityToolkitMediaElement(isAndroidForegroundServiceEnabled: true);

        RegisterServices(builder.Services);
        RegisterViewModels(builder.Services);
        RegisterViews(builder.Services);

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }

    // Singleton: one shared instance for the whole app lifetime.
    private static void RegisterServices(IServiceCollection services)
    {
        services.AddYouTubeServices();

        services.AddSingleton(_ => new PlaybackQueue());
        services.AddSingleton<MediaElementAudioPlayer>();
        services.AddSingleton<IAudioPlayer>(sp => sp.GetRequiredService<MediaElementAudioPlayer>());
        services.AddSingleton<PlayerService>();
    }

    // The main page lives for the whole app and owns the player state, so its ViewModel is a singleton.
    private static void RegisterViewModels(IServiceCollection services)
    {
        services.AddSingleton<MainViewModel>();
    }

    private static void RegisterViews(IServiceCollection services)
    {
        services.AddSingleton<MainPage>();
    }
}
