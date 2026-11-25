using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Sync;

namespace YtMusicPlayer.Core.Tests.Sync;

public class LibrarySnapshotSerializerTests
{
    [Fact]
    public void CompressedRoundTrip_KeepsEverything()
    {
        var at = new DateTime(2026, 11, 25, 20, 15, 30, 123, DateTimeKind.Utc).AddTicks(4567);
        var snapshot = new LibrarySnapshot
        {
            Tracks = [new Track("a", "Belle", "Notre-Dame de Paris", TimeSpan.FromSeconds(272), "https://img/a", "Album")],
            Likes = [new("a", at)],
            Playlists = [new("p", "Мій плейлист", at, at, ["a"])],
            History = [new("a", at)],
            Tombstones = [new(SyncItemKind.Playlist, "old", at)],
        };
        var json = LibrarySnapshotSerializer.ToJson(snapshot);

        var restored = LibrarySnapshotSerializer.FromJson(LibrarySnapshotSerializer.Decompress(LibrarySnapshotSerializer.Compress(json)));

        Assert.Equal(json, LibrarySnapshotSerializer.ToJson(restored));
        Assert.Equal(at, restored.Likes[0].LikedAtUtc); // to the tick
        Assert.Contains("Playlist", json, StringComparison.Ordinal); // enums as readable text, not numbers
    }

    [Fact]
    public void FileFromOlderAppVersion_GetsEmptyListsForWhatItLacks()
    {
        // Written before search history, settings and sessions were synced.
        const string json = """{"formatVersion":2,"tracks":[],"likes":[{"trackId":"a","likedAtUtc":"2026-11-01T12:00:00Z"}],"playlists":[],"history":[],"tombstones":[]}""";

        var snapshot = LibrarySnapshotSerializer.FromJson(json);
        var merged = LibrarySnapshotMerger.Merge(LibrarySnapshot.Empty, snapshot);

        Assert.Empty(snapshot.SearchHistory);
        Assert.Empty(snapshot.Settings);
        Assert.Empty(snapshot.Sessions);
        Assert.Equal("a", Assert.Single(merged.Likes).TrackId);
        Assert.Empty(LibrarySnapshotSerializer.HistoryFromJson("""{"formatVersion":1,"month":"2026-11"}""").Plays);
    }

    [Fact]
    public void FileFromNewerAppVersion_IsRejected()
    {
        var ex = Assert.Throws<LibrarySyncException>(() => LibrarySnapshotSerializer.FromJson("""{"formatVersion":99}"""));

        Assert.Equal(LibrarySyncError.UnsupportedFormat, ex.Error);
    }

    [Theory]
    [InlineData("history-2026-11.json.gz", "2026-11")]
    [InlineData("library.json.gz", null)]
    [InlineData("history-oops.json.gz", null)]
    public void HistoryFileNames_RoundTrip(string fileName, string? month)
    {
        Assert.Equal(month, SyncFiles.MonthOfHistoryFile(fileName));
        if (month is not null)
        {
            Assert.Equal(fileName, SyncFiles.HistoryMonth(month));
        }
    }
}
