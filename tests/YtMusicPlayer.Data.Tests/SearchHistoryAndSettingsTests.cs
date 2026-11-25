using Microsoft.Data.Sqlite;

namespace YtMusicPlayer.Data.Tests;

public sealed class SearchHistoryAndSettingsTests : IDisposable
{
    private readonly Device _pc = new();
    private readonly Device _phone = new();

    public void Dispose()
    {
        _pc.Dispose();
        _phone.Dispose();
    }

    [Fact]
    public async Task Search_RepeatedQueryMovesUp_RegardlessOfCase_AndOnly15AreKept()
    {
        for (var i = 0; i < 16; i++)
        {
            await _pc.Searches.AddAsync("query " + i);
        }

        await _pc.Searches.AddAsync("  QUERY   5 ");

        var recent = await _pc.Searches.GetRecentAsync();
        Assert.Equal(15, recent.Count);
        Assert.Equal("QUERY 5", recent[0]);
        Assert.DoesNotContain("query 0", recent); // the oldest fell off
        Assert.Single(recent, q => q.Equals("query 5", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Search_RemovedAndAddedQueries_ReachTheOtherDevice()
    {
        await _pc.Searches.AddAsync("daft punk");
        await _pc.Searches.AddAsync("abba");
        await _phone.Sync.MergeAsync(await _pc.Sync.ExportAsync());
        Assert.Equal(["abba", "daft punk"], await _phone.Searches.GetRecentAsync());

        await _pc.Searches.RemoveAsync("Daft Punk");
        Assert.True(await _phone.Sync.MergeAsync(await _pc.Sync.ExportAsync()));
        Assert.Equal(["abba"], await _phone.Searches.GetRecentAsync());

        await _phone.Searches.ClearAsync();
        await _pc.Sync.MergeAsync(await _phone.Sync.ExportAsync());
        Assert.Empty(await _pc.Searches.GetRecentAsync());
    }

    [Fact]
    public async Task Settings_SameValueIsNotAChange_LegacyValueNeverOverrides()
    {
        var announced = 0;
        _pc.Changes.Changed += (_, _) => announced++;

        await _pc.Settings.SetAsync("player.autoplay", "false");
        await _pc.Settings.SetAsync("player.autoplay", "false");
        await _pc.Settings.SetIfMissingAsync("player.autoplay", "true");

        Assert.Equal("false", await _pc.Settings.GetAsync("player.autoplay"));
        Assert.Equal(1, announced);
        Assert.Null(await _pc.Settings.GetAsync("missing"));
    }

    [Fact]
    public async Task Settings_ChangedValueReachesTheOtherDevice_OverALegacyOne()
    {
        await _phone.Settings.SetIfMissingAsync("player.autoplay", "true"); // from preferences of an older version
        await _pc.Settings.SetAsync("player.autoplay", "false");

        Assert.True(await _phone.Sync.MergeAsync(await _pc.Sync.ExportAsync()));

        Assert.Equal("false", await _phone.Settings.GetAsync("player.autoplay"));
    }

    private sealed class Device : IDisposable
    {
        private readonly SqliteConnection _connection = new("Data Source=:memory:");

        public Device()
        {
            _connection.Open();
            var factory = new InMemoryContextFactory(_connection);
            using (var db = factory.CreateDbContext())
            {
                LibraryDatabaseMigrator.Migrate(db);
            }

            Searches = new SqliteSearchHistoryRepository(factory, TimeProvider.System, Changes);
            Settings = new SqliteSettingsRepository(factory, TimeProvider.System, Changes);
            Sync = new SqliteLibrarySyncRepository(factory);
        }

        public LibraryChangeNotifier Changes { get; } = new();

        public SqliteSearchHistoryRepository Searches { get; }

        public SqliteSettingsRepository Settings { get; }

        public SqliteLibrarySyncRepository Sync { get; }

        public void Dispose() => _connection.Dispose();
    }
}
