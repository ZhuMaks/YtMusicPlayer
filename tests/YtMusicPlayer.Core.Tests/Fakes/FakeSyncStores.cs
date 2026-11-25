using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Sync;

namespace YtMusicPlayer.Core.Tests.Fakes;

/// <summary>A local library held in memory; merging uses the real merge rules.</summary>
internal sealed class FakeSyncRepository : ILibrarySyncRepository
{
    private readonly Dictionary<string, SyncFileState> _states = new(StringComparer.Ordinal);

    public LibrarySnapshot Library { get; set; } = LibrarySnapshot.Empty;

    public List<SyncedPlay> Plays { get; } = [];

    public Dictionary<string, Track> Tracks { get; } = new(StringComparer.Ordinal);

    public void AddPlay(Track track, DateTime playedAtUtc)
    {
        Tracks[track.Id] = track;
        Plays.Add(new SyncedPlay(track.Id, playedAtUtc));
    }

    public Task<LibrarySnapshot> ExportAsync(CancellationToken cancellationToken = default) => Task.FromResult(Library);

    public Task<bool> MergeAsync(LibrarySnapshot remote, CancellationToken cancellationToken = default)
    {
        var before = LibrarySnapshotSerializer.ToJson(Library);
        Library = LibrarySnapshotMerger.Merge(Library, remote with { History = [] });
        return Task.FromResult(before != LibrarySnapshotSerializer.ToJson(Library));
    }

    public Task<IReadOnlyDictionary<string, int>> GetHistoryMonthCountsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, int>>(Plays
            .GroupBy(p => SyncFiles.MonthKey(p.PlayedAtUtc), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal));

    public Task<HistoryMonthSnapshot> ExportHistoryMonthAsync(string month, CancellationToken cancellationToken = default)
    {
        var plays = Plays
            .Where(p => SyncFiles.MonthKey(p.PlayedAtUtc) == month)
            .OrderByDescending(p => p.PlayedAtUtc)
            .ThenBy(p => p.TrackId, StringComparer.Ordinal)
            .ToList();

        return Task.FromResult(new HistoryMonthSnapshot
        {
            Month = month,
            Tracks = plays.Select(p => p.TrackId).Distinct().Order(StringComparer.Ordinal).Select(id => Tracks[id]).ToList(),
            Plays = plays,
        });
    }

    public Task<int> MergeHistoryMonthAsync(HistoryMonthSnapshot remote, CancellationToken cancellationToken = default)
    {
        foreach (var track in remote.Tracks)
        {
            Tracks.TryAdd(track.Id, track);
        }

        var added = remote.Plays.Where(p => !Plays.Contains(p)).ToList();
        Plays.AddRange(added);
        return Task.FromResult(added.Count);
    }

    public Task<IReadOnlyDictionary<string, SyncFileState>> GetFileStatesAsync(string accountId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, SyncFileState>>(new Dictionary<string, SyncFileState>(_states, StringComparer.Ordinal));

    public Task SaveFileStateAsync(string accountId, SyncFileState state, CancellationToken cancellationToken = default)
    {
        _states[state.Name] = state;
        return Task.CompletedTask;
    }
}

/// <summary>The cloud folder held in memory; counts transfers per file.</summary>
internal sealed class FakeRemoteStore : IRemoteLibraryStore
{
    private readonly Dictionary<string, (byte[] Content, long Version)> _files = new(StringComparer.Ordinal);

    public List<string> Downloaded { get; } = [];

    public List<string> Uploaded { get; } = [];

    /// <summary>Thrown by every call when set.</summary>
    public Exception? Failure { get; set; }

    public LibrarySnapshot? Library =>
        _files.TryGetValue(SyncFiles.Library, out var file)
            ? LibrarySnapshotSerializer.FromJson(LibrarySnapshotSerializer.Decompress(file.Content))
            : null;

    public HistoryMonthSnapshot? Month(string month) =>
        _files.TryGetValue(SyncFiles.HistoryMonth(month), out var file)
            ? LibrarySnapshotSerializer.HistoryFromJson(LibrarySnapshotSerializer.Decompress(file.Content))
            : null;

    public Task<IReadOnlyList<RemoteFileInfo>> ListAsync(CancellationToken cancellationToken = default) =>
        Failure is null
            ? Task.FromResult<IReadOnlyList<RemoteFileInfo>>(_files.Select(f => new RemoteFileInfo(f.Key, f.Value.Version)).ToList())
            : Task.FromException<IReadOnlyList<RemoteFileInfo>>(Failure);

    public Task<byte[]?> DownloadAsync(string name, CancellationToken cancellationToken = default)
    {
        Downloaded.Add(name);
        return Task.FromResult(_files.TryGetValue(name, out var file) ? file.Content : null);
    }

    public Task<long> UploadAsync(string name, byte[] content, CancellationToken cancellationToken = default)
    {
        Uploaded.Add(name);
        return Task.FromResult(Write(name, content));
    }

    /// <summary>A change made by another device.</summary>
    public void Put(LibrarySnapshot snapshot) =>
        Write(SyncFiles.Library, LibrarySnapshotSerializer.Compress(LibrarySnapshotSerializer.ToJson(snapshot)));

    public void Put(HistoryMonthSnapshot month) =>
        Write(SyncFiles.HistoryMonth(month.Month), LibrarySnapshotSerializer.Compress(LibrarySnapshotSerializer.ToJson(month)));

    public void PutRaw(string name, byte[] content) => Write(name, content);

    private long Write(string name, byte[] content)
    {
        var version = _files.TryGetValue(name, out var file) ? file.Version + 1 : 1;
        _files[name] = (content, version);
        return version;
    }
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
