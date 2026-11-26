using Microsoft.Data.Sqlite;
using YtMusicPlayer.Core.Downloads;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Data.Tests;

public sealed class SqliteDownloadRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly SqliteDownloadRepository _repository;

    public SqliteDownloadRepositoryTests()
    {
        _connection.Open();
        var factory = new InMemoryContextFactory(_connection);
        using (var db = factory.CreateDbContext())
        {
            LibraryDatabaseMigrator.Migrate(db);
        }

        _repository = new SqliteDownloadRepository(factory);
    }

    public void Dispose() => _connection.Dispose();

    private static DownloadedTrack D(string id, int minutesAgo) => new(
        new Track(id, "Title " + id, "Artist", TimeSpan.FromMinutes(3), "/downloads/" + id + ".jpg"),
        "/downloads/" + id + ".webm",
        1000,
        new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero).AddMinutes(-minutesAgo));

    [Fact]
    public async Task KeepsDownloads_NewestFirst_WithAllTheirData()
    {
        await _repository.AddAsync(D("old", 10));
        await _repository.AddAsync(D("new", 1));

        var all = await _repository.GetAllAsync();

        Assert.Equal(["new", "old"], all.Select(d => d.Track.Id));
        Assert.Equal(D("new", 1), all[0]);
    }

    [Fact]
    public async Task AddingAgain_Replaces_AndRemoveWorks()
    {
        await _repository.AddAsync(D("a", 10));
        await _repository.AddAsync(D("a", 1) with { SizeBytes = 2000 });
        await _repository.AddAsync(D("b", 5));

        Assert.Equal(2000, (await _repository.GetAllAsync()).Single(d => d.Track.Id == "a").SizeBytes);

        await _repository.RemoveAsync("a");
        Assert.Equal(["b"], (await _repository.GetAllAsync()).Select(d => d.Track.Id));

        await _repository.RemoveAllAsync();
        Assert.Empty(await _repository.GetAllAsync());
    }
}
