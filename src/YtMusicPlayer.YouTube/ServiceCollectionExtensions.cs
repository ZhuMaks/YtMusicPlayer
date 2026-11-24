using Microsoft.Extensions.DependencyInjection;
using YoutubeExplode;
using YtMusicPlayer.Core.Abstractions;

namespace YtMusicPlayer.YouTube;

/// <summary>Registers the YouTube implementations of Core interfaces.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds YouTube search and stream resolving. The app calls this one method and never
    /// references YoutubeExplode directly, so the library can be replaced in one place.
    /// </summary>
    public static IServiceCollection AddYouTubeServices(this IServiceCollection services)
    {
        services.AddSingleton<YoutubeClient>();
        services.AddSingleton<ITrackSearchService, YoutubeExplodeSearchService>();
        services.AddSingleton<IAudioStreamResolver, YoutubeExplodeStreamResolver>();
        return services;
    }
}
