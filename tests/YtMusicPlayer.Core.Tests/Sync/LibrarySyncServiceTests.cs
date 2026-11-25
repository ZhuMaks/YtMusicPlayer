using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.Core.Tests.Fakes;

namespace YtMusicPlayer.Core.Tests.Sync;

public sealed class LibrarySyncServiceTests : IDisposable
{
    private static readonly DateTime s_likedAt = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Track s_track = new("t", "T", "A", TimeSpan.FromMinutes(3));

    private readonly FakeAuth _auth = new();
    private readonly FakeSyncRepository _local = new();
    private readonly FakeRemoteStore _remote = new();
    private readonly LibrarySyncService _sync;

    public LibrarySyncServiceTests()
    {
        _sync = new LibrarySyncService(_auth, _local, _remote, new FakeChangeNotifier(), TimeProvider.System);
    }

    public void Dispose() => _sync.Dispose();

    private static LibrarySnapshot LikedOne(string id) => new()
    {
        Tracks = [new Track(id, "T", "A", TimeSpan.FromMinutes(3))],
        Likes = [new SyncedLike(id, s_likedAt)],
    };

    private static DateTime Day(int month, int day) => new(2026, month, day, 18, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task SignedOut_DoesNotTouchTheCloud()
    {
        _auth.IsSignedIn = false;

        await _sync.SyncAsync();

        Assert.Equal(LibrarySyncState.Off, _sync.State);
        Assert.Empty(_remote.Uploaded);
    }

    [Fact]
    public async Task SavedSession_IsRestoredBeforeSyncing()
    {
        _auth.IsSignedIn = false;
        _auth.HasSavedSession = true;

        await _sync.SyncAsync();

        Assert.Equal(LibrarySyncState.UpToDate, _sync.State);
    }

    [Fact]
    public async Task FirstSync_UploadsTheLocalLibrary_ThenNothingWhileUnchanged()
    {
        _local.Library = LikedOne("a");

        await _sync.SyncAsync();
        await _sync.SyncAsync();

        Assert.Equal([SyncFiles.Library], _remote.Uploaded);
        Assert.Empty(_remote.Downloaded); // the second sync saw the same version and skipped the file
        Assert.Equal("a", Assert.Single(_remote.Library!.Likes).TrackId);
        Assert.NotNull(_sync.LastSyncedAt);
    }

    [Fact]
    public async Task ChangesFromAnotherDevice_AreMergedAndReported()
    {
        _remote.Put(LikedOne("b"));
        var updates = 0;
        _sync.LibraryUpdated += (_, _) => updates++;

        await _sync.SyncAsync();

        Assert.Equal("b", Assert.Single(_local.Library.Likes).TrackId);
        Assert.Equal(1, updates);
        Assert.Empty(_remote.Uploaded); // the cloud already had exactly the merged library
    }

    [Fact]
    public async Task BothSidesChanged_UploadsTheMergedLibrary()
    {
        _local.Library = LikedOne("a");
        _remote.Put(LikedOne("b"));

        await _sync.SyncAsync();

        Assert.Equal(["a", "b"], _remote.Library!.Likes.Select(l => l.TrackId));
    }

    [Fact]
    public async Task DamagedCloudFile_IsReplaced()
    {
        _local.Library = LikedOne("a");
        _remote.PutRaw(SyncFiles.Library, [1, 2, 3]);

        await _sync.SyncAsync();

        Assert.Equal(LibrarySyncState.UpToDate, _sync.State);
        Assert.Equal("a", Assert.Single(_remote.Library!.Likes).TrackId);
    }

    [Fact]
    public async Task History_IsSyncedPerMonth_AndOnlyChangedMonthsAreTransferred()
    {
        _local.AddPlay(s_track, Day(10, 5));
        _local.AddPlay(s_track, Day(11, 20));

        await _sync.SyncAsync();
        Assert.Equal(
            [SyncFiles.Library, SyncFiles.HistoryMonth("2026-10"), SyncFiles.HistoryMonth("2026-11")],
            _remote.Uploaded);
        Assert.Single(_remote.Month("2026-10")!.Plays);

        // Nothing changed: no transfers at all.
        _remote.Uploaded.Clear();
        await _sync.SyncAsync();
        Assert.Empty(_remote.Uploaded);
        Assert.Empty(_remote.Downloaded);

        // A new play in November: only November goes up.
        _local.AddPlay(s_track, Day(11, 25));
        await _sync.SyncAsync();
        Assert.Equal([SyncFiles.HistoryMonth("2026-11")], _remote.Uploaded);
        Assert.Equal(2, _remote.Month("2026-11")!.Plays.Count);
    }

    [Fact]
    public async Task HistoryFromAnotherDevice_IsAdded()
    {
        _remote.Put(new HistoryMonthSnapshot
        {
            Month = "2026-09",
            Tracks = [s_track],
            Plays = [new SyncedPlay("t", Day(9, 2)), new SyncedPlay("t", Day(9, 1))],
        });
        var updates = 0;
        _sync.LibraryUpdated += (_, _) => updates++;

        await _sync.SyncAsync();

        Assert.Equal(2, _local.Plays.Count);
        Assert.Equal(1, updates);
        Assert.DoesNotContain(SyncFiles.HistoryMonth("2026-09"), _remote.Uploaded);
    }

    [Theory]
    [InlineData(LibrarySyncError.PermissionMissing)]
    [InlineData(LibrarySyncError.ServiceDisabled)]
    public async Task KnownFailure_IsReported(LibrarySyncError error)
    {
        _remote.Failure = new LibrarySyncException(error, "nope");

        await _sync.SyncAsync();

        Assert.Equal(LibrarySyncState.Failed, _sync.State);
        Assert.Equal(error, _sync.LastError);
    }

    [Fact]
    public async Task NoConnection_IsReportedAsNetworkError()
    {
        _remote.Failure = new HttpRequestException("offline");

        await _sync.SyncAsync();

        Assert.Equal(LibrarySyncError.Network, _sync.LastError);
    }
}
