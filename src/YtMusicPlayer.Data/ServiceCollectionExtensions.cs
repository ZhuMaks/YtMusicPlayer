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
        return services;
    }

    /// <summary>
    /// Creates the database file and tables on first launch.
    /// EnsureCreated is enough while the schema is young; EF migrations replace it
    /// once the schema starts changing between released versions.
    /// </summary>
    public static void EnsureLibraryDatabaseCreated(this IServiceProvider services)
    {
        using var db = services.GetRequiredService<IDbContextFactory<LibraryDbContext>>().CreateDbContext();
        db.Database.EnsureCreated();
    }
}
