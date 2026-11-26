using System.Collections.Concurrent;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Downloads;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Tests.Fakes;

// Fakes for the downloads: a downloader that writes tiny files (and can hold or fail),
// an in-memory repository and switchable conditions.

internal sealed class FakeDownloader : ITrackDownloader
{
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _running;
    private int _maxRunning;

    public bool Hold { get; set; }

    public ConcurrentBag<string> Failing { get; } = [];

    public int Running => Volatile.Read(ref _running);

    public int MaxRunning => Volatile.Read(ref _maxRunning);

    public void Release() => _released.TrySetResult();

    public async Task<DownloadResult> DownloadAsync(Track track, string folder, IProgress<double>? progress, CancellationToken cancellationToken = default)
    {
        var now = Interlocked.Increment(ref _running);
        InterlockedMax(ref _maxRunning, now);
        try
        {
            if (Hold)
            {
                await _released.Task.WaitAsync(cancellationToken);
            }

            if (Failing.Contains(track.Id))
            {
                throw new HttpRequestException("offline");
            }

            progress?.Report(0.5);
            var audio = Path.Combine(folder, track.Id + ".webm");
            var cover = Path.Combine(folder, track.Id + ".jpg");
            await File.WriteAllTextAsync(audio, "abc", cancellationToken);
            await File.WriteAllTextAsync(cover, "jpg", cancellationToken);
            progress?.Report(1);
            return new DownloadResult(audio, 3, cover);
        }
        finally
        {
            Interlocked.Decrement(ref _running);
        }
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        while ((current = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, current) != current)
        {
        }
    }
}

internal sealed class FakeRepository : IDownloadRepository
{
    private readonly ConcurrentDictionary<string, DownloadedTrack> _rows = new();

    public IReadOnlyList<DownloadedTrack> Rows => _rows.Values.ToList();

    public Task<IReadOnlyList<DownloadedTrack>> GetAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DownloadedTrack>>(_rows.Values.ToList());

    public Task AddAsync(DownloadedTrack download, CancellationToken cancellationToken = default)
    {
        _rows[download.Track.Id] = download;
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string trackId, CancellationToken cancellationToken = default)
    {
        _rows.TryRemove(trackId, out _);
        return Task.CompletedTask;
    }

    public Task RemoveAllAsync(CancellationToken cancellationToken = default)
    {
        _rows.Clear();
        return Task.CompletedTask;
    }
}

internal sealed class FakeConditions : IDownloadConditions
{
    public event EventHandler? Changed;

    public bool Allowed { get; set; } = true;

    public bool CanDownloadNow => Allowed;

    public void Allow()
    {
        Allowed = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
