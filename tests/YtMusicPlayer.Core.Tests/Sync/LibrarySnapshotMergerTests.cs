using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Sync;

namespace YtMusicPlayer.Core.Tests.Sync;

public class LibrarySnapshotMergerTests
{
    private static readonly DateTime s_t0 = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    private static Track TrackOf(string id) => new(id, "Title " + id, "Artist", TimeSpan.FromMinutes(3));

    private static DateTime At(int minutes) => s_t0.AddMinutes(minutes);

    [Fact]
    public void LikesFromBothSides_AreJoined()
    {
        var local = new LibrarySnapshot { Tracks = [TrackOf("a")], Likes = [new("a", At(1))] };
        var remote = new LibrarySnapshot { Tracks = [TrackOf("b")], Likes = [new("b", At(2))] };

        var merged = LibrarySnapshotMerger.Merge(local, remote);

        Assert.Equal(["a", "b"], merged.Likes.Select(l => l.TrackId));
        Assert.Equal(["a", "b"], merged.Tracks.Select(t => t.Id));
    }

    [Fact]
    public void UnlikeAfterLike_RemovesTheLike_AndKeepsTheTombstone()
    {
        var local = new LibrarySnapshot { Tracks = [TrackOf("a")], Likes = [new("a", At(1))] };
        var remote = new LibrarySnapshot { Tombstones = [new(SyncItemKind.Like, "a", At(5))] };

        var merged = LibrarySnapshotMerger.Merge(local, remote);

        Assert.Empty(merged.Likes);
        Assert.Single(merged.Tombstones);
        Assert.Empty(merged.Tracks); // nothing refers to the track any more
    }

    [Fact]
    public void LikeAfterUnlike_WinsOverTheOldDeletion()
    {
        var local = new LibrarySnapshot { Tracks = [TrackOf("a")], Likes = [new("a", At(10))] };
        var remote = new LibrarySnapshot { Tombstones = [new(SyncItemKind.Like, "a", At(5))] };

        var merged = LibrarySnapshotMerger.Merge(local, remote);

        Assert.Equal("a", Assert.Single(merged.Likes).TrackId);
        Assert.Empty(merged.Tombstones);
    }

    [Fact]
    public void Playlist_NewerVersionWinsAsAWhole()
    {
        var older = new SyncedPlaylist("p", "Old name", At(0), At(1), ["a", "b"]);
        var newer = new SyncedPlaylist("p", "New name", At(0), At(2), ["b"]);
        var tracks = new[] { TrackOf("a"), TrackOf("b") };

        var merged = LibrarySnapshotMerger.Merge(
            new LibrarySnapshot { Tracks = tracks, Playlists = [newer] },
            new LibrarySnapshot { Tracks = tracks, Playlists = [older] });

        var playlist = Assert.Single(merged.Playlists);
        Assert.Equal("New name", playlist.Name);
        Assert.Equal(["b"], playlist.TrackIds);
    }

    [Fact]
    public void DeletedPlaylist_StaysDeleted_UnlessEditedAfterTheDeletion()
    {
        var playlist = new SyncedPlaylist("p", "Mix", At(0), At(1), []);
        var deleted = new LibrarySnapshot { Tombstones = [new(SyncItemKind.Playlist, "p", At(3))] };

        Assert.Empty(LibrarySnapshotMerger.Merge(new LibrarySnapshot { Playlists = [playlist] }, deleted).Playlists);

        var editedLater = playlist with { UpdatedAtUtc = At(4) };
        var merged = LibrarySnapshotMerger.Merge(new LibrarySnapshot { Playlists = [editedLater] }, deleted);
        Assert.Single(merged.Playlists);
        Assert.Empty(merged.Tombstones);
    }

    [Fact]
    public void History_IsJoinedWithoutDuplicates_NewestFirst()
    {
        var local = new LibrarySnapshot { Tracks = [TrackOf("a")], History = [new("a", At(1)), new("a", At(3))] };
        var remote = new LibrarySnapshot { Tracks = [TrackOf("a")], History = [new("a", At(3)), new("a", At(2))] };

        var merged = LibrarySnapshotMerger.Merge(local, remote);

        Assert.Equal([At(3), At(2), At(1)], merged.History.Select(p => p.PlayedAtUtc));
    }

    [Fact]
    public void TrackMetadata_CloudCopyWins_ButKeepsKnownDetails()
    {
        var local = new LibrarySnapshot { Tracks = [new Track("a", "Old", "X", TimeSpan.FromMinutes(3), "https://img/a")], Likes = [new("a", At(1))] };
        var remote = new LibrarySnapshot { Tracks = [new Track("a", "New", "X", TimeSpan.Zero)], Likes = [new("a", At(1))] };

        var track = Assert.Single(LibrarySnapshotMerger.Merge(local, remote).Tracks);

        Assert.Equal("New", track.Title);
        Assert.Equal(TimeSpan.FromMinutes(3), track.Duration);
        Assert.Equal("https://img/a", track.ThumbnailUrl);
    }

    [Fact]
    public void SearchHistory_RemovalsWin_CaseDoesNotMatter_NewestFirst()
    {
        var local = new LibrarySnapshot { SearchHistory = [new("Daft Punk", At(1)), new("abba", At(2))] };
        var remote = new LibrarySnapshot
        {
            SearchHistory = [new("ABBA", At(5)), new("queen", At(4))],
            Tombstones = [new(SyncItemKind.SearchQuery, "DAFT PUNK", At(3))],
        };

        var merged = LibrarySnapshotMerger.Merge(local, remote);

        Assert.Equal(["ABBA", "queen"], merged.SearchHistory.Select(s => s.Query));
    }

    [Fact]
    public void SearchHistory_KeepsOnlyTheNewestQueries()
    {
        var many = Enumerable.Range(0, 20).Select(i => new SyncedSearch("q" + i, At(i))).ToList();

        var merged = LibrarySnapshotMerger.Merge(new LibrarySnapshot { SearchHistory = many }, LibrarySnapshot.Empty);

        Assert.Equal(15, merged.SearchHistory.Count);
        Assert.Equal("q19", merged.SearchHistory[0].Query);
    }

    [Fact]
    public void Settings_LaterChangeWins()
    {
        var local = new LibrarySnapshot { Settings = [new("player.autoplay", "false", At(5)), new("x", "1", At(1))] };
        var remote = new LibrarySnapshot { Settings = [new("player.autoplay", "true", At(2))] };

        var merged = LibrarySnapshotMerger.Merge(local, remote);

        Assert.Equal([("player.autoplay", "false"), ("x", "1")], merged.Settings.Select(s => (s.Key, s.Value)));
    }

    [Fact]
    public void Sessions_NewerPerDevice_AndTheirTracksAreKept()
    {
        var local = new LibrarySnapshot
        {
            Tracks = [TrackOf("a"), TrackOf("b")],
            Sessions = [new("pc", "PC", ["a"], TimeSpan.FromSeconds(10), At(1)), new("phone", "Phone", ["b"], TimeSpan.Zero, At(9))],
        };
        var remote = new LibrarySnapshot
        {
            Tracks = [TrackOf("c")],
            Sessions = [new("pc", "PC", ["c"], TimeSpan.FromSeconds(42), At(5))],
        };

        var merged = LibrarySnapshotMerger.Merge(local, remote);

        Assert.Equal([("pc", "c"), ("phone", "b")], merged.Sessions.Select(s => (s.DeviceId, s.TrackIds[0])));
        Assert.Equal(["b", "c"], merged.Tracks.Select(t => t.Id)); // "a" belonged only to the replaced session
    }

    [Fact]
    public void Result_DoesNotDependOnWhichSideIsLocal()
    {
        var tracks = new[] { TrackOf("a"), TrackOf("b"), TrackOf("c") };
        var a = new LibrarySnapshot
        {
            Tracks = tracks,
            Likes = [new("a", At(1)), new("b", At(2))],
            Playlists = [new("p", "Mine", At(0), At(5), ["a", "c"])],
            History = [new("c", At(7))],
            Tombstones = [new(SyncItemKind.Like, "c", At(4))],
            SearchHistory = [new("Song", At(2))],
            Settings = [new("player.autoplay", "true", At(1))],
        };
        var b = new LibrarySnapshot
        {
            Tracks = tracks,
            Likes = [new("c", At(3))],
            Playlists = [new("p", "Theirs", At(0), At(6), ["b"]), new("q", "Other", At(1), At(1), [])],
            Tombstones = [new(SyncItemKind.Like, "b", At(8))],
            SearchHistory = [new("song", At(2))],
            Settings = [new("player.autoplay", "false", At(1))],
        };

        var ab = LibrarySnapshotSerializer.ToJson(LibrarySnapshotMerger.Merge(a, b));
        var ba = LibrarySnapshotSerializer.ToJson(LibrarySnapshotMerger.Merge(b, a));

        Assert.Equal(ab, ba);
    }
}
