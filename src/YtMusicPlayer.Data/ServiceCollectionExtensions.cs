using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using YtMusicPlayer.Core.Abstractions;

namespace YtMusicPlayer.Data;

/// <summary>Registers the local library database.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Adds the SQLite library stored at <paramref name="databasePath"/>.</summary>
    public static IServiceCollection AddLibraryDatabase(this IServiceCollection services, string databasePath)
    {
        services.AddDbContextFactory<LibraryDbContext>(options => options.UseSqlite($"Data Source={databasePath}"));
        services.AddSingleton<ILibraryRepository, SqliteLibraryRepository>();
        services.AddSingleton<IPlaylistRepository, SqlitePlaylistRepository>();
        services.AddSingleton<ILibrarySyncRepository, SqliteLibrarySyncRepository>();
        services.AddSingleton<ISearchHistoryRepository, SqliteSearchHistoryRepository>();
        services.AddSingleton<ISettingsRepository, SqliteSettingsRepository>();
        services.AddSingleton<IPlaybackSessionRepository, SqlitePlaybackSessionRepository>();
        services.AddSingleton<IDownloadRepository, SqliteDownloadRepository>();
        services.AddSingleton<IHistoryRepository, SqliteHistoryRepository>();

        // One notifier: the repositories raise it through the concrete type, sync listens through the interface.
        services.AddSingleton<LibraryChangeNotifier>();
        services.AddSingleton<ILibraryChangeNotifier>(sp => sp.GetRequiredService<LibraryChangeNotifier>());
        return services;
    }

    /// <summary>Creates the database on first launch, or upgrades an older one (see <see cref="LibraryDatabaseMigrator"/>).</summary>
    public static void EnsureLibraryDatabaseCreated(this IServiceProvider services)
    {
        using var db = services.GetRequiredService<IDbContextFactory<LibraryDbContext>>().CreateDbContext();
        LibraryDatabaseMigrator.Migrate(db);
    }
}
