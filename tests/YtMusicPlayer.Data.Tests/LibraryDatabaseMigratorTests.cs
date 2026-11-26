using Microsoft.Data.Sqlite;

namespace YtMusicPlayer.Data.Tests;

/// <summary>Upgrading a database created by an older app version keeps and fixes its data.</summary>
public sealed class LibraryDatabaseMigratorTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly InMemoryContextFactory _factory;

    public LibraryDatabaseMigratorTests()
    {
        _connection.Open();
        _factory = new InMemoryContextFactory(_connection);
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task NewDatabase_IsCreatedAtCurrentVersion()
    {
        using (var db = _factory.CreateDbContext())
        {
            LibraryDatabaseMigrator.Migrate(db);
        }

        Assert.Equal(LibraryDatabaseMigrator.CurrentVersion, Scalar("PRAGMA user_version;"));
        Assert.Empty(await new SqliteLibraryRepository(_factory, new LibraryChangeNotifier()).GetRecentlyPlayedAsync(10));
    }

    [Fact]
    public async Task Version1Database_IsUpgraded_AndOldImportIsRemoved()
    {
        // The schema of the first app version, with an (untagged) imported history in it.
        Execute("""
            CREATE TABLE Tracks (Id TEXT PRIMARY KEY, Title TEXT NOT NULL, Artist TEXT NOT NULL,
                                 Duration TEXT NOT NULL, ThumbnailUrl TEXT NULL, Album TEXT NULL);
            CREATE TABLE LikedTracks (TrackId TEXT PRIMARY KEY, LikedAtUtc TEXT NOT NULL);
            CREATE TABLE History (Id INTEGER PRIMARY KEY AUTOINCREMENT, TrackId TEXT NOT NULL, PlayedAtUtc TEXT NOT NULL);
            INSERT INTO Tracks VALUES ('app', 'App', 'A', '00:03:00', 'https://i.ytimg.com/vi/app/hqdefault.jpg', NULL);
            INSERT INTO Tracks VALUES ('imp', 'Imported', 'B', '00:00:00', NULL, NULL);
            INSERT INTO Tracks VALUES ('old', 'Old, played later', 'C', '00:04:00', NULL, NULL);
            INSERT INTO History (TrackId, PlayedAtUtc) VALUES ('app', '2026-11-24 10:00:00');
            INSERT INTO History (TrackId, PlayedAtUtc) VALUES ('imp', '2020-01-01 10:00:00');
            INSERT INTO History (TrackId, PlayedAtUtc) VALUES ('old', '2019-05-01 10:00:00');
            """);

        using (var db = _factory.CreateDbContext())
        {
            LibraryDatabaseMigrator.Migrate(db);
        }

        var repository = new SqliteLibraryRepository(_factory, new LibraryChangeNotifier());
        Assert.Equal(LibraryDatabaseMigrator.CurrentVersion, Scalar("PRAGMA user_version;"));

        // Tables added by later versions work in the upgraded database.
        var playlists = new SqlitePlaylistRepository(_factory, TimeProvider.System, new LibraryChangeNotifier());
        var id = await playlists.CreateAsync("Saved", [new Core.Models.Track("app", "App", "A", TimeSpan.FromMinutes(3))]);
        Assert.Single((await playlists.GetAsync(id))!.Tracks);
        var downloads = new SqliteDownloadRepository(_factory);
        await downloads.AddAsync(new Core.Downloads.DownloadedTrack(
            new Core.Models.Track("app", "App", "A", TimeSpan.FromMinutes(3)), "/downloads/app.webm", 10, DateTimeOffset.UtcNow));
        Assert.Single(await downloads.GetAllAsync());

        // Only the play from the app is left; the imported tracks are gone completely.
        var plays = await repository.GetMostPlayedAsync(DateTimeOffset.MinValue, 10);
        Assert.Equal(["app"], plays.Select(p => p.Track.Id));
        Assert.Equal(0, Scalar("SELECT COUNT(*) FROM Tracks WHERE Id IN ('imp', 'old');"));
        Assert.Equal("https://i.ytimg.com/vi/app/mqdefault.jpg", plays[0].Track.ThumbnailUrl);
    }

    [Fact]
    public void AFileDatabase_UsesTheWriteAheadLog()
    {
        // WAL needs a real file (an in-memory database has no log): readers then never wait for a writer.
        var path = Path.Combine(Path.GetTempPath(), $"ytmp-wal-{Guid.NewGuid():N}.db3");
        try
        {
            using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False"))
            {
                connection.Open();
                using var db = new InMemoryContextFactory(connection).CreateDbContext();
                LibraryDatabaseMigrator.Migrate(db);

                using var command = connection.CreateCommand();
                command.CommandText = "PRAGMA journal_mode;";
                Assert.Equal("wal", (string?)command.ExecuteScalar());
            }
        }
        finally
        {
            foreach (var file in new[] { path, path + "-wal", path + "-shm" })
            {
                File.Delete(file);
            }
        }
    }

    private void Execute(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private long Scalar(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        return (long)command.ExecuteScalar()!;
    }
}
