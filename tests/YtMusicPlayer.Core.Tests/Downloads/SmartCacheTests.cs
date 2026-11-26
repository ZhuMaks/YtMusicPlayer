using YtMusicPlayer.Core.Downloads;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Tests.Fakes;

namespace YtMusicPlayer.Core.Tests.Downloads;

public sealed class SmartCacheTests : IDisposable
{
    private const long Megabyte = 1024 * 1024;

    private static readonly DateTimeOffset s_now = new(2026, 11, 26, 18, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ytmp-cache-" + Guid.NewGuid().ToString("N"));
    private readonly FakeLibrary _library = new();
    private readonly FakeRepository _repository = new();
    private readonly DownloadManager _downloads;
    private readonly SmartCache _cache;

    public SmartCacheTests()
    {
        _downloads = new DownloadManager(new FakeDownloader(), _repository, new FakeConditions(), TimeProvider.System, _folder);
        _cache = new SmartCache(_downloads, _library, new FixedTimeProvider(s_now)) { IsEnabled = true, LimitBytes = 12 * Megabyte };
    }

    public void Dispose()
    {
        _downloads.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static Track T(string id) => new(id, "Title " + id, "Artist", TimeSpan.FromMinutes(4));

    [Fact]
    public async Task KeepsTheMostPlayed_ThenLiked_WithinTheLimit()
    {
        _library.Play(T("a"), 5, s_now.AddDays(-1));
        _library.Play(T("b"), 3, s_now.AddDays(-2));
        _library.Play(T("c"), 2, s_now.AddDays(-1));   // too few plays
        _library.Play(T("old"), 9, s_now.AddDays(-90)); // too long ago
        _library.Liked.Add(T("liked"));

        // About 5 MB is assumed per track: two fit into 12 MB.
        Assert.Equal(2, await _cache.RefreshAsync(canDownload: true));
        await WaitUntil(() => _downloads.GetDownloaded().Count == 2);

        Assert.Equal(["a", "b"], _downloads.GetDownloaded().Select(d => d.Track.Id).Order());
        Assert.All(_downloads.GetDownloaded(), d => Assert.True(d.IsAutomatic));
    }

    [Fact]
    public async Task RemovesWhatDroppedOut_ButNeverTheUsersOwnDownloads()
    {
        _library.Play(T("a"), 5, s_now.AddDays(-1));
        await _cache.RefreshAsync(canDownload: true);
        _downloads.Enqueue([T("mine")]);
        await WaitUntil(() => _downloads.GetDownloaded().Count == 2);

        _library.History.Clear();
        await _cache.RefreshAsync(canDownload: true);

        Assert.Equal(["mine"], _downloads.GetDownloaded().Select(d => d.Track.Id));
    }

    [Fact]
    public async Task OnMobileData_OnlyRemoves_AndSwitchedOff_GivesTheSpaceBack()
    {
        _library.Play(T("a"), 5, s_now.AddDays(-1));
        Assert.Equal(0, await _cache.RefreshAsync(canDownload: false));
        Assert.Equal(0, _downloads.PendingCount);

        await _cache.RefreshAsync(canDownload: true);
        await WaitUntil(() => _downloads.GetDownloaded().Count == 1);

        _cache.IsEnabled = false;
        await _cache.RefreshAsync(canDownload: true);
        Assert.Empty(_downloads.GetDownloaded());
    }

    [Fact]
    public async Task DownloadingACachedTrack_MakesItTheUsers()
    {
        _library.Play(T("a"), 5, s_now.AddDays(-1));
        await _cache.RefreshAsync(canDownload: true);
        await WaitUntil(() => _downloads.GetDownloaded().Count == 1);

        Assert.Equal(1, _downloads.Enqueue([T("a")]));

        Assert.False(_downloads.GetDownloaded().Single().IsAutomatic);
        await WaitUntil(() => !_repository.Rows.Single().IsAutomatic);

        // Now the cache leaves it alone even when it drops out.
        _library.History.Clear();
        await _cache.RefreshAsync(canDownload: true);
        Assert.Single(_downloads.GetDownloaded());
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
}
