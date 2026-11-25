using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Sync;

namespace YtMusicPlayer.Core.Tests.Fakes;

/// <summary>A local library held in memory; merging uses the real merge rules.</summary>
internal sealed class FakeSyncRepository : ILibrarySyncRepository
{
    public LibrarySnapshot Library { get; set; } = LibrarySnapshot.Empty;

    public Task<LibrarySnapshot> ExportAsync(CancellationToken cancellationToken = default) => Task.FromResult(Library);

    public Task<bool> MergeAsync(LibrarySnapshot remote, CancellationToken cancellationToken = default)
    {
        var before = LibrarySnapshotSerializer.ToJson(Library);
        Library = LibrarySnapshotMerger.Merge(Library, remote);
        return Task.FromResult(before != LibrarySnapshotSerializer.ToJson(Library));
    }
}

/// <summary>The cloud file held in memory.</summary>
internal sealed class FakeRemoteStore : IRemoteLibraryStore
{
    public byte[]? Content { get; set; }

    public int Downloads { get; private set; }

    public int Uploads { get; private set; }

    /// <summary>Thrown by every call when set.</summary>
    public Exception? Failure { get; set; }

    public LibrarySnapshot? Snapshot =>
        Content is null ? null : LibrarySnapshotSerializer.FromJson(LibrarySnapshotSerializer.Decompress(Content));

    public Task<byte[]?> DownloadAsync(CancellationToken cancellationToken = default)
    {
        Downloads++;
        return Failure is null ? Task.FromResult(Content) : Task.FromException<byte[]?>(Failure);
    }

    public Task UploadAsync(byte[] content, CancellationToken cancellationToken = default)
    {
        if (Failure is not null)
        {
            return Task.FromException(Failure);
        }

        Uploads++;
        Content = content;
        return Task.CompletedTask;
    }

    public void Put(LibrarySnapshot snapshot) =>
        Content = LibrarySnapshotSerializer.Compress(LibrarySnapshotSerializer.ToJson(snapshot));
}

/// <summary>Never reports changes (the tests call SyncAsync directly).</summary>
internal sealed class FakeChangeNotifier : ILibraryChangeNotifier
{
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }
}
