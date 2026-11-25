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
