using Microsoft.Data.Sqlite;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Sync;

namespace YtMusicPlayer.Data.Tests;

/// <summary>Two "devices", each with its own in-memory database, exchanging snapshots.</summary>
public sealed class SqliteLibrarySyncRepositoryTests : IDisposable
{
    private static readonly Track s_a = new("a", "A", "X", TimeSpan.FromMinutes(3), "https://img/a");
    private static readonly Track s_b = new("b", "B", "Y", TimeSpan.FromMinutes(4), "https://img/b");

    private readonly Device _pc = new();
    private readonly Device _phone = new();

    public void Dispose()
    {
        _pc.Dispose();
        _phone.Dispose();
    }

    [Fact]
    public async Task Unlike_AndPlaylistDeletion_LeaveTombstones()
    {
        await _pc.Library.SetLikedAsync(s_a, true);
        await _pc.Library.SetLikedAsync(s_a, false);
        var id = await _pc.Playlists.CreateAsync("Mix", [s_b]);
        await _pc.Playlists.DeleteAsync(id);

        var snapshot = await _pc.Sync.ExportAsync();

        Assert.Empty(snapshot.Likes);
        Assert.Empty(snapshot.Playlists);
        Assert.Equal([(SyncItemKind.Like, "a"), (SyncItemKind.Playlist, id)], snapshot.Tombstones.Select(t => (t.Kind, t.Id)));
    }

    [Fact]
    public async Task LikeAgain_RemovesTheTombstone()
    {
        await _pc.Library.SetLikedAsync(s_a, true);
        await _pc.Library.SetLikedAsync(s_a, false);
        await _pc.Library.SetLikedAsync(s_a, true);

        Assert.Empty((await _pc.Sync.ExportAsync()).Tombstones);
    }

    [Fact]
    public async Task ChangesOnOneDevice_AppearOnTheOther()
    {
        await _pc.Library.SetLikedAsync(s_a, true);
        var id = await _pc.Playlists.CreateAsync("Road trip", [s_b, s_a]);
        await _pc.Library.AddToHistoryAsync(s_b, DateTimeOffset.UtcNow);

        Assert.True(await _phone.Sync.MergeAsync(await _pc.Sync.ExportAsync()));

        Assert.Equal([s_a], await _phone.Library.GetLikedTracksAsync());
        var playlist = await _phone.Playlists.GetAsync(id);
        Assert.Equal("Road trip", playlist!.Title);
        Assert.Equal(["b", "a"], playlist.Tracks.Select(t => t.Id));
        Assert.Equal([s_b], await _phone.Library.GetRecentlyPlayedAsync(10));

        // Both devices now have the same library: nothing more to merge, same snapshot.
        Assert.False(await _phone.Sync.MergeAsync(await _pc.Sync.ExportAsync()));
        Assert.Equal(
            LibrarySnapshotSerializer.ToJson(await _pc.Sync.ExportAsync()),
            LibrarySnapshotSerializer.ToJson(await _phone.Sync.ExportAsync()));
    }

    [Fact]
    public async Task DeletionsOnOneDevice_ReachTheOther()
    {
        await _pc.Library.SetLikedAsync(s_a, true);
        var id = await _pc.Playlists.CreateAsync("Mix", [s_a]);
        await _phone.Sync.MergeAsync(await _pc.Sync.ExportAsync());

        await _pc.Library.SetLikedAsync(s_a, false);
        await _pc.Playlists.DeleteAsync(id);
        await _phone.Sync.MergeAsync(await _pc.Sync.ExportAsync());

        Assert.Empty(await _phone.Library.GetLikedTracksAsync());
        Assert.Empty(await _phone.Playlists.GetPlaylistsAsync());
    }

    [Fact]
    public async Task EditedPlaylist_ReplacesTheOlderCopy()
    {
        var id = await _pc.Playlists.CreateAsync("Mix", [s_a, s_b]);
        await _phone.Sync.MergeAsync(await _pc.Sync.ExportAsync());

        await _phone.Playlists.RenameAsync(id, "Better mix");
        await _phone.Playlists.ReorderAsync(id, ["b", "a"]);
        await _pc.Sync.MergeAsync(await _phone.Sync.ExportAsync());

        var playlist = await _pc.Playlists.GetAsync(id);
        Assert.Equal("Better mix", playlist!.Title);
        Assert.Equal(["b", "a"], playlist.Tracks.Select(t => t.Id));
    }

    [Fact]
    public async Task UserChanges_AreAnnounced_MergesAreNot()
    {
        var announced = 0;
        _phone.Changes.Changed += (_, _) => announced++;

        await _phone.Library.SetLikedAsync(s_a, true);
        await _phone.Library.SetLikedAsync(s_a, true); // already liked: no change
        await _phone.Playlists.CreateAsync("Mix", [s_a]);
        Assert.Equal(2, announced);

        await _pc.Library.SetLikedAsync(s_b, true);
        await _phone.Sync.MergeAsync(await _pc.Sync.ExportAsync());
        Assert.Equal(2, announced);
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

            Library = new SqliteLibraryRepository(factory, Changes);
            Playlists = new SqlitePlaylistRepository(factory, TimeProvider.System, Changes);
            Sync = new SqliteLibrarySyncRepository(factory);
        }

        public LibraryChangeNotifier Changes { get; } = new();

        public SqliteLibraryRepository Library { get; }

        public SqlitePlaylistRepository Playlists { get; }

        public SqliteLibrarySyncRepository Sync { get; }

        public void Dispose() => _connection.Dispose();
    }
}
