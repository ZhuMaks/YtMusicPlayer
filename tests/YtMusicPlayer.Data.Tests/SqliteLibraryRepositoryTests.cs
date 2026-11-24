using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Data.Tests;

/// <summary>
/// Runs the repository against a real SQLite engine in memory: the SQL is exactly
/// what runs in the app, but nothing touches the disk and every test starts clean.
/// </summary>
public sealed class SqliteLibraryRepositoryTests : IDisposable
{
    private static readonly Track s_trackA = new("a", "Track A", "Artist 1", TimeSpan.FromMinutes(3));
    private static readonly Track s_trackB = new("b", "Track B", "Artist 2", TimeSpan.FromMinutes(4));

    // An in-memory database lives only while a connection to it is open.
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly SqliteLibraryRepository _repository;

    public SqliteLibraryRepositoryTests()
    {
        _connection.Open();
        var factory = new InMemoryContextFactory(_connection);
        using (var db = factory.CreateDbContext())
        {
            db.Database.EnsureCreated();
        }

        _repository = new SqliteLibraryRepository(factory);
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task SetLiked_True_MakesTrackLiked()
    {
        await _repository.SetLikedAsync(s_trackA, isLiked: true);

        Assert.True(await _repository.IsLikedAsync("a"));
        Assert.Equal(s_trackA, Assert.Single(await _repository.GetLikedTracksAsync()));
    }

    [Fact]
    public async Task SetLiked_False_RemovesLike()
    {
        await _repository.SetLikedAsync(s_trackA, isLiked: true);

        await _repository.SetLikedAsync(s_trackA, isLiked: false);

        Assert.False(await _repository.IsLikedAsync("a"));
        Assert.Empty(await _repository.GetLikedTracksAsync());
    }

    [Fact]
    public async Task SetLiked_Twice_DoesNotDuplicate()
    {
        await _repository.SetLikedAsync(s_trackA, isLiked: true);
        await _repository.SetLikedAsync(s_trackA, isLiked: true);

        Assert.Single(await _repository.GetLikedTracksAsync());
    }

    [Fact]
    public async Task RecentlyPlayed_IsDistinct_AndNewestFirst()
    {
        var start = new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
        await _repository.AddToHistoryAsync(s_trackA, start);
        await _repository.AddToHistoryAsync(s_trackB, start.AddMinutes(4));
        await _repository.AddToHistoryAsync(s_trackA, start.AddMinutes(8));

        var recent = await _repository.GetRecentlyPlayedAsync(10);

        Assert.Equal(["a", "b"], recent.Select(t => t.Id));
    }

    [Fact]
    public async Task MostPlayed_CountsPlaysSinceDate_MostPlayedFirst()
    {
        var start = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
        await _repository.AddToHistoryAsync(s_trackA, start.AddDays(-10)); // before "since": ignored
        await _repository.AddToHistoryAsync(s_trackA, start.AddDays(1));
        await _repository.AddToHistoryAsync(s_trackB, start.AddDays(2));
        await _repository.AddToHistoryAsync(s_trackB, start.AddDays(3));

        var result = await _repository.GetMostPlayedAsync(start, 10);

        Assert.Equal([("b", 2), ("a", 1)], result.Select(r => (r.Track.Id, r.PlayCount)));
    }

    [Fact]
    public async Task ImportHistory_SkipsDuplicates_AndKeepsExistingTrackDetails()
    {
        var at = new DateTimeOffset(2025, 5, 1, 10, 0, 0, TimeSpan.Zero);
        await _repository.AddToHistoryAsync(s_trackA, at); // already known, with a real duration
        var importedA = s_trackA with { Duration = TimeSpan.Zero };

        var added = await _repository.ImportHistoryAsync(
        [
            new PlayRecord(importedA, at),              // same play: skipped
            new PlayRecord(importedA, at.AddDays(1)),   // new play of a known track
            new PlayRecord(s_trackB, at.AddDays(2)),
            new PlayRecord(s_trackB, at.AddDays(2)),    // duplicate inside the import
        ]);

        Assert.Equal(2, added);
        var plays = await _repository.GetMostPlayedAsync(DateTimeOffset.MinValue, 10);
        Assert.Equal(TimeSpan.FromMinutes(3), plays.Single(p => p.Track.Id == "a").Track.Duration);
        Assert.Equal(2, plays.Single(p => p.Track.Id == "a").PlayCount);
        Assert.Equal(1, plays.Single(p => p.Track.Id == "b").PlayCount);
    }

    [Fact]
    public async Task History_UpdatesTrackMetadata()
    {
        await _repository.AddToHistoryAsync(s_trackA, DateTimeOffset.UtcNow);

        await _repository.AddToHistoryAsync(s_trackA with { Title = "Renamed" }, DateTimeOffset.UtcNow.AddMinutes(1));

        Assert.Equal("Renamed", Assert.Single(await _repository.GetRecentlyPlayedAsync(10)).Title);
    }

    private sealed class InMemoryContextFactory(SqliteConnection connection) : IDbContextFactory<LibraryDbContext>
    {
        public LibraryDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<LibraryDbContext>().UseSqlite(connection).Options);
    }
}
