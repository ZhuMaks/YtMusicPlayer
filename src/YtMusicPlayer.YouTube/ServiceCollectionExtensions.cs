using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using YoutubeExplode;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.YouTube.Api;
using YtMusicPlayer.YouTube.Auth;
using YtMusicPlayer.YouTube.Drive;
using YtMusicPlayer.YouTube.Lyrics;
using YtMusicPlayer.YouTube.Playback;

namespace YtMusicPlayer.YouTube;

/// <summary>Registers the YouTube implementations of Core interfaces.</summary>
public static class ServiceCollectionExtensions
{
    // Key of the HttpClient used for Google APIs (keyed services, .NET 8+).
    private const string GoogleHttpClientKey = "google";

    /// <summary>
    /// Adds YouTube search and stream resolving. The app calls this one method and never
    /// references YoutubeExplode directly, so the library can be replaced in one place.
    /// </summary>
    /// <param name="services">DI container.</param>
    /// <param name="cacheFolder">Folder for small caches kept between runs (track loudness).</param>
    public static IServiceCollection AddYouTubeServices(this IServiceCollection services, string? cacheFolder = null)
    {
        // One watch page download gives the loudness (levelling) and the view count (player).
        services.AddSingleton(_ => new YouTubeWatchPageService(
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(15) })
            {
                Timeout = TimeSpan.FromSeconds(15),
            },
            cacheFolder is null ? null : Path.Combine(cacheFolder, "loudness.json")));
        services.AddSingleton<ILoudnessService>(sp => sp.GetRequiredService<YouTubeWatchPageService>());
        services.AddSingleton<IVideoStatsService>(sp => sp.GetRequiredService<YouTubeWatchPageService>());

        services.TryAddSingleton(TimeProvider.System);

        // Managed SocketsHttpHandler instead of the platform default: on Android the default is the
        // Java-based AndroidMessageHandler, where even disposing a response does network I/O - and
        // YoutubeExplode disposes responses on the calling (UI) thread, which Android forbids
        // (NetworkOnMainThreadException). PooledConnectionLifetime picks up DNS changes.
        services.AddSingleton(_ => new YoutubeClient(new HttpClient(
            new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(15) })));
        services.AddSingleton<ITrackSearchService, YoutubeExplodeSearchService>();
        services.AddSingleton<IPlaylistSearchService, YoutubeExplodePlaylistSearchService>();
        services.AddSingleton<ISearchSuggestionService>(_ => new YouTubeSearchSuggestions(new HttpClient(
            new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(15) })
        {
            Timeout = TimeSpan.FromSeconds(5),
        }));
        services.AddSingleton<ISearchViewCounts>(_ => new InnertubeSearchViewCounts(new HttpClient(
            new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(15) })
        {
            Timeout = TimeSpan.FromSeconds(10),
        }));
        services.AddSingleton<IChannelService>(sp => new YoutubeExplodeChannelService(
            sp.GetRequiredService<YoutubeClient>(),
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(15) })
            {
                Timeout = TimeSpan.FromSeconds(20),
            }));
        // Streams and downloads go through a client that is replaced when YouTube rejects it.
        services.AddSingleton(_ => new YoutubeClientProvider(YoutubeClientProvider.CreateDefault));
        services.AddSingleton<YoutubeExplodeStreamResolver>();
        services.AddSingleton<IAudioStreamResolver>(sp => sp.GetRequiredService<YoutubeExplodeStreamResolver>());
        services.AddSingleton<ITrackDownloader>(sp => new YoutubeExplodeTrackDownloader(
            sp.GetRequiredService<YoutubeClientProvider>(),
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(15) })
            {
                Timeout = TimeSpan.FromSeconds(20),
            }));
        services.AddSingleton<IRadioService, YoutubeExplodeRadioService>();
        services.AddSingleton<IChartService, YoutubeExplodeChartService>();

        services.AddSingleton<ISkipSegmentService>(_ => new SponsorBlockService(new HttpClient(
            new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(15) })
        {
            Timeout = TimeSpan.FromSeconds(10),
            DefaultRequestHeaders = { { "User-Agent", "YtMusicPlayer/1.0 (https://github.com/ZhuMaks/YtMusicPlayer)" } },
        }));

        // LRCLIB asks every client to name itself in the User-Agent (app, version, project URL).
        services.AddSingleton<ILyricsService>(_ => new LrcLibLyricsService(new HttpClient(
            new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(15) })
        {
            Timeout = TimeSpan.FromSeconds(15),
            DefaultRequestHeaders = { { "User-Agent", "YtMusicPlayer/1.0 (https://github.com/ZhuMaks/YtMusicPlayer)" } },
        }));
        return services;
    }

    /// <summary>
    /// Adds Google sign-in (<see cref="IAuthService"/>), YouTube playlists (<see cref="IPlaylistProvider"/>)
    /// and the cloud side of library sync (<see cref="IRemoteLibraryStore"/>).
    /// The app must also register <see cref="ITokenStore"/> and <see cref="IAuthorizationBroker"/>
    /// (how the sign-in page is shown depends on the platform).
    /// </summary>
    /// <param name="services">DI container.</param>
    /// <param name="secrets">OAuth client, or null if not configured (sign-in is then unavailable).</param>
    public static IServiceCollection AddGoogleAccountServices(this IServiceCollection services, GoogleClientSecrets? secrets)
    {
        services.TryAddSingleton(TimeProvider.System);

        // One long-lived HttpClient. PooledConnectionLifetime makes it pick up DNS changes,
        // the usual problem of HttpClient instances that live for the whole app lifetime.
        services.AddKeyedSingleton(GoogleHttpClientKey, (_, _) => new HttpClient(
            new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(15) })
        {
            Timeout = TimeSpan.FromSeconds(30),
        });

        // Makes the OAuth client of a Google Cloud project; the app can switch projects at run time
        // (an invite code, or the user's own project), see GoogleAuthService.UseClientAsync.
        services.AddSingleton(sp => new GoogleOAuthClientFactory(
            sp.GetRequiredKeyedService<HttpClient>(GoogleHttpClientKey),
            sp.GetRequiredService<TimeProvider>()));

        services.AddSingleton(sp =>
        {
            var client = secrets is null ? null : sp.GetRequiredService<GoogleOAuthClientFactory>().Create(secrets);
            return new GoogleAuthService(client, sp.GetRequiredService<ITokenStore>(), sp.GetRequiredService<IAuthorizationBroker>(), sp.GetRequiredService<TimeProvider>());
        });
        services.AddSingleton<IAuthService>(sp => sp.GetRequiredService<GoogleAuthService>());

        services.AddSingleton<IPlaylistProvider>(sp => new YouTubePlaylistProvider(
            sp.GetRequiredKeyedService<HttpClient>(GoogleHttpClientKey),
            sp.GetRequiredService<IAuthService>()));

        // View counts of whole lists, 50 videos per request.
        services.AddSingleton<IViewCountBatch>(sp => new YouTubeViewCountBatch(
            sp.GetRequiredKeyedService<HttpClient>(GoogleHttpClientKey),
            sp.GetRequiredService<IAuthService>()));

        // Library sync between devices: one file in the app's hidden Google Drive folder.
        services.AddSingleton<IRemoteLibraryStore>(sp => new GoogleDriveLibraryStore(
            sp.GetRequiredKeyedService<HttpClient>(GoogleHttpClientKey),
            sp.GetRequiredService<IAuthService>()));

        return services;
    }
}
