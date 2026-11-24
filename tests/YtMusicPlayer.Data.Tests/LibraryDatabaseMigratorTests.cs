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
        Assert.Equal(0, await new SqliteLibraryRepository(_factory).GetImportedPlayCountAsync());
    }

    [Fact]
    public async Task Version1Database_IsUpgraded_AndOldImportIsTagged()
    {
        // The schema of the first app version (no Source column), with an untagged import.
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

        var repository = new SqliteLibraryRepository(_factory);
        Assert.Equal(2, Scalar("PRAGMA user_version;"));
        Assert.Equal(2, await repository.GetImportedPlayCountAsync());
        Assert.Equal(["app"], (await repository.GetRecentlyPlayedAsync(10)).Select(t => t.Id));
        Assert.Equal("https://i.ytimg.com/vi/app/mqdefault.jpg", (await repository.GetRecentlyPlayedAsync(10))[0].ThumbnailUrl);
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
