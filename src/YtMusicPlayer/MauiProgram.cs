using Microsoft.Extensions.Logging;
using YtMusicPlayer.Core.Playback;
using YtMusicPlayer.ViewModels;
using YtMusicPlayer.Views;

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
        services.AddSingleton(_ => new PlaybackQueue());
    }

    // Transient: a new instance every time a page asks for it.
    private static void RegisterViewModels(IServiceCollection services)
    {
        services.AddTransient<MainViewModel>();
    }

    private static void RegisterViews(IServiceCollection services)
    {
        services.AddTransient<MainPage>();
    }
}
