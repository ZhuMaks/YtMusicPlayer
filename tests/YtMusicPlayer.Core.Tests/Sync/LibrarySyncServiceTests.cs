using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.Core.Tests.Fakes;

namespace YtMusicPlayer.Core.Tests.Sync;

public sealed class LibrarySyncServiceTests : IDisposable
{
    private static readonly DateTime s_likedAt = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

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

    [Fact]
    public async Task SignedOut_DoesNotTouchTheCloud()
    {
        _auth.IsSignedIn = false;

        await _sync.SyncAsync();

        Assert.Equal(LibrarySyncState.Off, _sync.State);
        Assert.Equal(0, _remote.Downloads);
    }

    [Fact]
    public async Task SavedSession_IsRestoredBeforeSyncing()
    {
        _auth.IsSignedIn = false;
        _auth.HasSavedSession = true;

        await _sync.SyncAsync();

        Assert.Equal(LibrarySyncState.UpToDate, _sync.State);
        Assert.Equal(1, _remote.Downloads);
    }

    [Fact]
    public async Task FirstSync_UploadsTheLocalLibrary_ThenNothingWhileUnchanged()
    {
        _local.Library = LikedOne("a");

        await _sync.SyncAsync();
        await _sync.SyncAsync();

        Assert.Equal(1, _remote.Uploads);
        Assert.Equal("a", Assert.Single(_remote.Snapshot!.Likes).TrackId);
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
        Assert.Equal(0, _remote.Uploads); // the cloud already had exactly the merged library
    }

    [Fact]
    public async Task BothSidesChanged_UploadsTheMergedLibrary()
    {
        _local.Library = LikedOne("a");
        _remote.Put(LikedOne("b"));

        await _sync.SyncAsync();

        Assert.Equal(["a", "b"], _remote.Snapshot!.Likes.Select(l => l.TrackId));
    }

    [Fact]
    public async Task DamagedCloudFile_IsReplaced()
    {
        _local.Library = LikedOne("a");
        _remote.Content = [1, 2, 3];

        await _sync.SyncAsync();

        Assert.Equal(LibrarySyncState.UpToDate, _sync.State);
        Assert.Equal("a", Assert.Single(_remote.Snapshot!.Likes).TrackId);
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
