using System.Collections.Concurrent;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Downloads;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Tests.Fakes;

namespace YtMusicPlayer.Core.Tests.Downloads;

public sealed class DownloadManagerTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ytmp-downloads-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDownloader _downloader = new();
    private readonly FakeRepository _repository = new();
    private readonly FakeConditions _conditions = new();
    private readonly DownloadManager _manager;

    public DownloadManagerTests()
    {
        _manager = new DownloadManager(_downloader, _repository, _conditions, TimeProvider.System, _folder);
    }

    public void Dispose()
    {
        _manager.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static Track T(string id) => new(id, "Title " + id, "Artist", TimeSpan.FromMinutes(3), "https://i.ytimg.com/" + id + ".jpg");

    [Fact]
    public async Task Enqueue_DownloadsTheTrack_AndRemembersIt()
    {
        Assert.Equal(1, _manager.Enqueue([T("a")]));

        await WaitUntil(() => _manager.GetState("a") == DownloadState.Downloaded);

        var path = _manager.GetLocalFile("a");
        Assert.NotNull(path);
        Assert.True(File.Exists(path));
        var stored = Assert.Single(await _repository.GetAllAsync());
        Assert.Equal("a", stored.Track.Id);
        Assert.Equal(path, stored.FilePath);

        // The saved cover replaces the web address.
        Assert.StartsWith(_folder, stored.Track.ThumbnailUrl, StringComparison.Ordinal);
        Assert.Equal(3, _manager.TotalBytes);
    }

    [Fact]
    public async Task ATrackAlreadyDownloadedOrQueued_IsNotAddedAgain()
    {
        _manager.Enqueue([T("a")]);
        await WaitUntil(() => _manager.GetState("a") == DownloadState.Downloaded);

        Assert.Equal(1, _manager.Enqueue([T("a"), T("b"), T("b")]));
    }

    [Fact]
    public async Task RunsAtMostTwoDownloadsAtATime()
    {
        _downloader.Hold = true;
        _manager.Enqueue([T("a"), T("b"), T("c"), T("d")]);

        await WaitUntil(() => _downloader.Running == DownloadManager.MaxParallel);
        await Task.Delay(50);
        Assert.Equal(DownloadManager.MaxParallel, _downloader.Running);
        Assert.Equal(DownloadState.Queued, _manager.GetState("c"));

        _downloader.Release();
        await WaitUntil(() => _manager.GetDownloaded().Count == 4);
        Assert.Equal(DownloadManager.MaxParallel, _downloader.MaxRunning);
    }

    [Fact]
    public async Task WaitsWhileTheConditionsDoNotAllow_ThenStarts()
    {
        _conditions.Allowed = false;
        _manager.Enqueue([T("a")]);

        await Task.Delay(50);
        Assert.Equal(DownloadState.Queued, _manager.GetState("a"));
        Assert.True(_manager.IsWaitingForConditions);

        _conditions.Allow();
        await WaitUntil(() => _manager.GetState("a") == DownloadState.Downloaded);
    }

    [Fact]
    public async Task AFailedDownload_IsMarked_AndCanBeRetried()
    {
        _downloader.Failing.Add("a");
        _manager.Enqueue([T("a")]);
        await WaitUntil(() => _manager.GetState("a") == DownloadState.Failed);

        _downloader.Failing.Clear();
        Assert.Equal(1, _manager.Enqueue([T("a")]));
        await WaitUntil(() => _manager.GetState("a") == DownloadState.Downloaded);
    }

    [Fact]
    public async Task Remove_DeletesTheFilesAndTheRow()
    {
        _manager.Enqueue([T("a")]);
        await WaitUntil(() => _manager.GetState("a") == DownloadState.Downloaded);
        var path = _manager.GetLocalFile("a")!;

        await _manager.RemoveAsync("a");

        Assert.Equal(DownloadState.None, _manager.GetState("a"));
        Assert.False(File.Exists(path));
        Assert.Empty(Directory.GetFiles(_folder));
        Assert.Empty(await _repository.GetAllAsync());
    }

    [Fact]
    public async Task RemovingARunningDownload_CancelsIt_AndKeepsNothing()
    {
        _downloader.Hold = true;
        _manager.Enqueue([T("a")]);
        await WaitUntil(() => _downloader.Running == 1);

        await _manager.RemoveAsync("a");
        await WaitUntil(() => _manager.PendingCount == 0);

        Assert.Equal(DownloadState.None, _manager.GetState("a"));
        Assert.Empty(await _repository.GetAllAsync());
    }

    [Fact]
    public async Task Initialize_ForgetsDownloadsWhoseFileIsGone()
    {
        Directory.CreateDirectory(_folder);
        var kept = Path.Combine(_folder, "kept.webm");
        await File.WriteAllTextAsync(kept, "abc");
        await _repository.AddAsync(new DownloadedTrack(T("kept"), kept, 3, DateTimeOffset.UtcNow));
        await _repository.AddAsync(new DownloadedTrack(T("gone"), Path.Combine(_folder, "gone.webm"), 3, DateTimeOffset.UtcNow));

        await _manager.InitializeAsync();

        Assert.Equal(DownloadState.Downloaded, _manager.GetState("kept"));
        Assert.Equal(DownloadState.None, _manager.GetState("gone"));
        Assert.Equal(["kept"], (await _repository.GetAllAsync()).Select(d => d.Track.Id));
    }

    [Fact]
    public async Task MoveAll_TakesTheFilesAndCoversToTheNewFolder()
    {
        _manager.Enqueue([T("a")]);
        await WaitUntil(() => _manager.GetState("a") == DownloadState.Downloaded);
        var newFolder = Path.Combine(_folder, "moved");

        Assert.Equal(1, await _manager.MoveAllAsync(newFolder));

        var moved = _manager.GetDownloaded().Single();
        Assert.Equal(Path.Combine(newFolder, "a.webm"), moved.FilePath);
        Assert.Equal(Path.Combine(newFolder, "a.jpg"), moved.Track.ThumbnailUrl);
        Assert.True(File.Exists(moved.FilePath));
        Assert.Empty(Directory.GetFiles(_folder));
        Assert.Equal(moved, (await _repository.GetAllAsync()).Single());
        Assert.Equal(newFolder, _manager.Folder);
    }

    [Fact]
    public async Task OfflineFirstResolver_PlaysDownloadedTracksFromTheirFile()
    {
        var online = new OnlineResolver();
        var resolver = new OfflineFirstStreamResolver(online, _manager);
        _manager.Enqueue([T("a")]);
        await WaitUntil(() => _manager.GetState("a") == DownloadState.Downloaded);

        var local = await resolver.ResolveAsync("a");
        var remote = await resolver.ResolveAsync("b");

        Assert.True(local.Url.IsFile);
        Assert.Equal("webm", local.Container);
        Assert.Equal(["b"], online.Asked);
        Assert.False(remote.Url.IsFile);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the downloads.");
            await Task.Delay(10);
        }
    }

    private sealed class OnlineResolver : IAudioStreamResolver
    {
        public List<string> Asked { get; } = [];

        public Task<AudioStreamInfo> ResolveAsync(string trackId, CancellationToken cancellationToken = default)
        {
            Asked.Add(trackId);
            return Task.FromResult(new AudioStreamInfo(new Uri("https://example.com/" + trackId), "webm", "opus", 160));
        }
    }
}
