using Microsoft.Data.Sqlite;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Data.Tests;

public sealed class SqliteHistoryRepositoryTests : IDisposable
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 26, 18, 0, 0, TimeSpan.Zero);
    private static readonly Track s_kino = new("kino", "Група крові", "Кіно", TimeSpan.FromMinutes(4));
    private static readonly Track s_queen = new("queen", "Killer Queen", "Queen", TimeSpan.FromMinutes(3));

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly SqliteLibraryRepository _library;
    private readonly SqliteHistoryRepository _history;

    public SqliteHistoryRepositoryTests()
    {
        _connection.Open();
        var factory = new InMemoryContextFactory(_connection);
        using (var db = factory.CreateDbContext())
        {
            LibraryDatabaseMigrator.Migrate(db);
        }

        _library = new SqliteLibraryRepository(factory, new LibraryChangeNotifier());
        _history = new SqliteHistoryRepository(factory);
    }

    public void Dispose() => _connection.Dispose();

    private async Task PlayAsync(Track track, int hoursAgo) => await _library.AddToHistoryAsync(track, s_now.AddHours(-hoursAgo));

    [Fact]
    public async Task Plays_ComePageByPage_NewestOrOldestFirst()
    {
        for (var i = 1; i <= 5; i++)
        {
            await PlayAsync(i % 2 == 0 ? s_kino : s_queen, i);
        }

        var first = await _history.GetPlaysAsync(new HistoryQuery(DateTimeOffset.MinValue, Max: 2));
        var second = await _history.GetPlaysAsync(new HistoryQuery(DateTimeOffset.MinValue, Max: 2, ContinueAfter: first[^1].PlayedAt));
        var oldest = await _history.GetPlaysAsync(new HistoryQuery(DateTimeOffset.MinValue, Max: 1, OldestFirst: true));

        Assert.Equal([s_now.AddHours(-1), s_now.AddHours(-2)], first.Select(p => p.PlayedAt));
        Assert.Equal([s_now.AddHours(-3), s_now.AddHours(-4)], second.Select(p => p.PlayedAt));
        Assert.Equal(s_now.AddHours(-5), oldest.Single().PlayedAt);
    }

    [Fact]
    public async Task Search_FindsTitleOrArtist_InAnyCase_EvenInCyrillic()
    {
        await PlayAsync(s_kino, 1);
        await PlayAsync(s_queen, 2);

        var byArtist = await _history.GetPlaysAsync(new HistoryQuery(DateTimeOffset.MinValue, Search: "кіно"));
        var byTitle = await _history.GetPlaysAsync(new HistoryQuery(DateTimeOffset.MinValue, Search: "KILLER"));

        Assert.Equal(["kino"], byArtist.Select(p => p.Track.Id));
        Assert.Equal(["queen"], byTitle.Select(p => p.Track.Id));
    }

    [Fact]
    public async Task Counts_Stats_AndPeriod()
    {
        await PlayAsync(s_kino, 1);
        await PlayAsync(s_kino, 2);
        await PlayAsync(s_kino, 30);
        await PlayAsync(s_queen, 3);

        var counts = await _history.GetTrackCountsAsync(new HistoryQuery(s_now.AddDays(-1)));
        Assert.Equal([("kino", 2), ("queen", 1)], counts.Select(c => (c.Track.Id, c.PlayCount)));

        var stats = await _history.GetStatsAsync(s_now.AddDays(-1));
        Assert.Equal(new HistoryStats(3, 2, TimeSpan.FromMinutes(11)), stats);

        Assert.Equal(3, await _history.GetPlayCountAsync("kino"));
        Assert.Equal(0, await _history.GetPlayCountAsync("nothing"));
    }
}
