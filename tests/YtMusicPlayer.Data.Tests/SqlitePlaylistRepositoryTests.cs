using Microsoft.Data.Sqlite;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Data.Tests;

public sealed class SqlitePlaylistRepositoryTests : IDisposable
{
    private static readonly Track[] s_tracks =
    [
        new("a", "A", "X", TimeSpan.FromMinutes(3), "https://img/a"),
        new("b", "B", "X", TimeSpan.FromMinutes(3), "https://img/b"),
        new("c", "C", "X", TimeSpan.FromMinutes(3), "https://img/c"),
    ];

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly SqlitePlaylistRepository _playlists;
    private readonly SqliteLibraryRepository _library;

    public SqlitePlaylistRepositoryTests()
    {
        _connection.Open();
        var factory = new InMemoryContextFactory(_connection);
        using (var db = factory.CreateDbContext())
        {
            LibraryDatabaseMigrator.Migrate(db);
        }

        _playlists = new SqlitePlaylistRepository(factory, TimeProvider.System, new LibraryChangeNotifier());
        _library = new SqliteLibraryRepository(factory, new LibraryChangeNotifier());
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task Create_KeepsOrder_AndListShowsCountAndCover()
    {
        var id = await _playlists.CreateAsync("  Saved mix ", [s_tracks[2], s_tracks[0], s_tracks[0]]);

        var playlist = await _playlists.GetAsync(id);
        Assert.Equal("Saved mix", playlist!.Title);
        Assert.Equal(["c", "a"], playlist.Tracks.Select(t => t.Id));

        var info = Assert.Single(await _playlists.GetPlaylistsAsync());
        Assert.Equal((2, "https://img/c", PlaylistSource.Local), (info.TrackCount, info.ThumbnailUrl, info.Source));
    }

    [Fact]
    public async Task AddTracks_AppendsAndSkipsDuplicates()
    {
        var id = await _playlists.CreateAsync("P", [s_tracks[0]]);

        var added = await _playlists.AddTracksAsync(id, [s_tracks[0], s_tracks[1]]);

        Assert.Equal(1, added);
        Assert.Equal(["a", "b"], (await _playlists.GetAsync(id))!.Tracks.Select(t => t.Id));
    }

    [Fact]
    public async Task Reorder_StoresNewOrder()
    {
        var id = await _playlists.CreateAsync("P", s_tracks);

        await _playlists.ReorderAsync(id, ["b", "c", "a"]);

        Assert.Equal(["b", "c", "a"], (await _playlists.GetAsync(id))!.Tracks.Select(t => t.Id));
    }

    [Fact]
    public async Task RemoveTrack_RemovesOnlyFromThatPlaylist()
    {
        var first = await _playlists.CreateAsync("1", s_tracks);
        var second = await _playlists.CreateAsync("2", s_tracks);

        await _playlists.RemoveTrackAsync(first, "b");

        Assert.Equal(["a", "c"], (await _playlists.GetAsync(first))!.Tracks.Select(t => t.Id));
        Assert.Equal(3, (await _playlists.GetAsync(second))!.Tracks.Count);
    }

    [Fact]
    public async Task RenameAndDelete()
    {
        var id = await _playlists.CreateAsync("Old", s_tracks);

        await _playlists.RenameAsync(id, "New");
        Assert.Equal("New", (await _playlists.GetAsync(id))!.Title);

        await _playlists.DeleteAsync(id);
        Assert.Null(await _playlists.GetAsync(id));
        Assert.Empty(await _playlists.GetPlaylistsAsync());
    }
}
