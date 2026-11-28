using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Downloads;

/// <summary>
/// Keeps tracks on the device: a queue of downloads (a few at a time, when the conditions allow),
/// the list of what is downloaded, and the local file of a track for offline playback.
/// </summary>
/// <remarks>
/// State lives in memory, guarded by one lock, and every change is announced through
/// <see cref="Changed"/> (on a background thread). The database only remembers finished downloads,
/// so after a restart the queue is empty and the downloaded tracks are all there.
/// </remarks>
public sealed class DownloadManager : IDisposable
{
    /// <summary>Downloads running at the same time: faster than one, without hogging the connection.</summary>
    public const int MaxParallel = 2;

    private readonly ITrackDownloader _downloader;
    private readonly IDownloadRepository _repository;
    private readonly IDownloadConditions _conditions;
    private readonly TimeProvider _time;
    private string _folder;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, DownloadedTrack> _downloaded = new(StringComparer.Ordinal);
    private readonly LinkedList<Track> _queue = new();
    private readonly Dictionary<string, CancellationTokenSource> _running = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _progress = new(StringComparer.Ordinal);
    private readonly HashSet<string> _failed = new(StringComparer.Ordinal);

    // Queued or running downloads asked for by the smart cache only (a request by the user clears it).
    private readonly HashSet<string> _automatic = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _shutdown = new();
    private Task? _loading;

    public DownloadManager(
        ITrackDownloader downloader,
        IDownloadRepository repository,
        IDownloadConditions conditions,
        TimeProvider time,
        string folder)
    {
        _downloader = downloader;
        _repository = repository;
        _conditions = conditions;
        _time = time;
        _folder = folder;
        _conditions.Changed += OnConditionsChanged;
    }

    /// <summary>Folder for new downloads (files downloaded earlier stay where they are unless moved).</summary>
    public string Folder
    {
        get
        {
            lock (_lock)
            {
                return _folder;
            }
        }

        set
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            lock (_lock)
            {
                _folder = value;
            }
        }
    }

    /// <summary>
    /// Moves every downloaded file (and its saved cover) into <paramref name="folder"/>, which then
    /// becomes the folder for new downloads. Returns how many tracks were moved.
    /// </summary>
    public async Task<int> MoveAllAsync(string folder, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        Directory.CreateDirectory(folder);
        Folder = folder;

        var moved = 0;
        foreach (var download in GetDownloaded())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = Path.Combine(folder, Path.GetFileName(download.FilePath));
            if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(download.FilePath), StringComparison.Ordinal)
                || !File.Exists(download.FilePath))
            {
                continue;
            }

            // File.Move also works across drives (it copies, then deletes).
            await Task.Run(() => File.Move(download.FilePath, target, overwrite: true), cancellationToken).ConfigureAwait(false);

            var track = download.Track;
            if (IsOwnCover(download) && File.Exists(track.ThumbnailUrl))
            {
                var coverTarget = Path.Combine(folder, Path.GetFileName(track.ThumbnailUrl!));
                File.Move(track.ThumbnailUrl!, coverTarget, overwrite: true);
                track = track with { ThumbnailUrl = coverTarget };
            }

            var updated = download with { Track = track, FilePath = target };
            lock (_lock)
            {
                if (_downloaded.ContainsKey(track.Id))
                {
                    _downloaded[track.Id] = updated;
                }
            }

            await _repository.AddAsync(updated, cancellationToken).ConfigureAwait(false);
            moved++;
        }

        Raise(null, DownloadState.Downloaded);
        return moved;
    }

    /// <summary>A download was queued, progressed, finished, failed or was removed. Any thread.</summary>
    public event EventHandler<DownloadChangedEventArgs>? Changed;

    /// <summary>Queued and running downloads.</summary>
    public int PendingCount
    {
        get
        {
            lock (_lock)
            {
                return _queue.Count + _running.Count;
            }
        }
    }

    /// <summary>Downloads are waiting because the conditions do not allow them (e.g. no Wi-Fi).</summary>
    public bool IsWaitingForConditions => PendingCount > 0 && !_conditions.CanDownloadNow;

    /// <summary>Space taken by the downloaded audio.</summary>
    public long TotalBytes
    {
        get
        {
            lock (_lock)
            {
                return _downloaded.Values.Sum(d => d.SizeBytes);
            }
        }
    }

    /// <summary>Space taken by the smart cache's own downloads.</summary>
    public long AutomaticBytes
    {
        get
        {
            lock (_lock)
            {
                return _downloaded.Values.Where(d => d.IsAutomatic).Sum(d => d.SizeBytes);
            }
        }
    }

    /// <summary>Reads what was downloaded before (once; later calls return the same task).</summary>
    public Task InitializeAsync()
    {
        lock (_lock)
        {
            // On a worker thread: SQLite's "async" calls run synchronously, and checking every file
            // on disk too would hold up the app's start on the UI thread.
            return _loading ??= Task.Run(LoadAsync);
        }
    }

    public DownloadState GetState(string trackId)
    {
        lock (_lock)
        {
            if (_downloaded.ContainsKey(trackId))
            {
                return DownloadState.Downloaded;
            }

            if (_running.ContainsKey(trackId))
            {
                return DownloadState.Downloading;
            }

            if (_queue.Any(t => t.Id == trackId))
            {
                return DownloadState.Queued;
            }

            return _failed.Contains(trackId) ? DownloadState.Failed : DownloadState.None;
        }
    }

    /// <summary>The audio file of a downloaded track, or null (also when the file has gone missing).</summary>
    public string? GetLocalFile(string trackId)
    {
        DownloadedTrack? download;
        lock (_lock)
        {
            _downloaded.TryGetValue(trackId, out download);
        }

        return download is not null && File.Exists(download.FilePath) ? download.FilePath : null;
    }

    /// <summary>Downloaded tracks, newest first.</summary>
    public IReadOnlyList<DownloadedTrack> GetDownloaded()
    {
        lock (_lock)
        {
            return _downloaded.Values.OrderByDescending(d => d.DownloadedAt).ToList();
        }
    }

    /// <summary>Queues the tracks that are not downloaded or queued yet; returns how many were added.</summary>
    /// <param name="tracks">Tracks to download.</param>
    /// <param name="automatic">
    /// Asked by the smart cache, which may remove them again. A track the user downloads is kept
    /// for good, even if the smart cache already had it (it becomes the user's).
    /// </param>
    public int Enqueue(IEnumerable<Track> tracks, bool automatic = false)
    {
        ArgumentNullException.ThrowIfNull(tracks);

        var added = new List<string>();
        var promoted = new List<DownloadedTrack>();
        lock (_lock)
        {
            foreach (var track in tracks)
            {
                if (_downloaded.TryGetValue(track.Id, out var existing))
                {
                    if (!automatic && existing.IsAutomatic)
                    {
                        var mine = existing with { IsAutomatic = false };
                        _downloaded[track.Id] = mine;
                        promoted.Add(mine);
                        added.Add(track.Id);
                    }

                    continue;
                }

                if (_running.ContainsKey(track.Id) || _queue.Any(t => t.Id == track.Id))
                {
                    if (!automatic && _automatic.Remove(track.Id))
                    {
                        added.Add(track.Id);
                    }

                    continue;
                }

                _failed.Remove(track.Id);
                _queue.AddLast(track);
                if (automatic)
                {
                    _automatic.Add(track.Id);
                }

                added.Add(track.Id);
            }
        }

        foreach (var download in promoted)
        {
            _ = _repository.AddAsync(download);
        }

        foreach (var id in added)
        {
            Raise(id, DownloadState.Queued);
        }

        Pump();
        return added.Count;
    }

    /// <summary>Cancels a queued or running download, or deletes a downloaded track.</summary>
    public async Task RemoveAsync(string trackId)
    {
        DownloadedTrack? removed = null;
        lock (_lock)
        {
            var queued = _queue.FirstOrDefault(t => t.Id == trackId);
            if (queued is not null)
            {
                _queue.Remove(queued);
            }

            // The running download cleans up after itself when it sees the cancellation.
            if (_running.TryGetValue(trackId, out var cts))
            {
                cts.Cancel();
            }

            if (_downloaded.Remove(trackId, out var download))
            {
                removed = download;
            }

            _failed.Remove(trackId);
            _automatic.Remove(trackId);
        }

        if (removed is not null)
        {
            DeleteFiles(removed);
            await _repository.RemoveAsync(trackId).ConfigureAwait(false);
        }

        Raise(trackId, DownloadState.None);
    }

    /// <summary>Cancels everything and deletes all downloaded tracks.</summary>
    public async Task RemoveAllAsync()
    {
        List<DownloadedTrack> removed;
        lock (_lock)
        {
            _queue.Clear();
            foreach (var cts in _running.Values)
            {
                cts.Cancel();
            }

            removed = [.. _downloaded.Values];
            _downloaded.Clear();
            _failed.Clear();
            _automatic.Clear();
        }

        foreach (var download in removed)
        {
            DeleteFiles(download);
        }

        await _repository.RemoveAllAsync().ConfigureAwait(false);
        Raise(null, DownloadState.None);
    }

    public void Dispose()
    {
        _conditions.Changed -= OnConditionsChanged;

        // Cancelled, not disposed: running downloads still hold linked tokens of it.
        _shutdown.Cancel();
    }

    private async Task LoadAsync()
    {
        var stored = await _repository.GetAllAsync().ConfigureAwait(false);
        var missing = new List<string>();
        lock (_lock)
        {
            foreach (var download in stored)
            {
                // Deleted by the system or the user (e.g. "clear data"): forget it.
                if (File.Exists(download.FilePath))
                {
                    _downloaded[download.Track.Id] = download;
                }
                else
                {
                    missing.Add(download.Track.Id);
                }
            }
        }

        foreach (var id in missing)
        {
            await _repository.RemoveAsync(id).ConfigureAwait(false);
        }

        Raise(null, DownloadState.Downloaded);
    }

    private void OnConditionsChanged(object? sender, EventArgs e)
    {
        Pump();

        // Waiting / not waiting is shown on screen.
        Raise(null, DownloadState.Queued);
    }

    // Starts queued downloads while there is a free slot and the conditions allow it.
    private void Pump()
    {
        while (_conditions.CanDownloadNow && !_shutdown.IsCancellationRequested)
        {
            Track next;
            CancellationTokenSource cts;
            lock (_lock)
            {
                if (_running.Count >= MaxParallel || _queue.First is not { } first)
                {
                    return;
                }

                next = first.Value;
                _queue.RemoveFirst();
                cts = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
                _running[next.Id] = cts;
                _progress[next.Id] = 0;
            }

            _ = RunAsync(next, cts);
        }
    }

    private async Task RunAsync(Track track, CancellationTokenSource cts)
    {
        Raise(track.Id, DownloadState.Downloading);
        var outcome = DownloadState.None;
        try
        {
            var folder = Folder;
            Directory.CreateDirectory(folder);
            var result = await _downloader.DownloadAsync(track, folder, new Reporter(this, track.Id), cts.Token).ConfigureAwait(false);

            // The saved cover replaces the web one, so the list looks right offline too.
            bool automatic;
            lock (_lock)
            {
                automatic = _automatic.Contains(track.Id);
            }

            var download = new DownloadedTrack(
                track with { ThumbnailUrl = result.ThumbnailPath ?? track.ThumbnailUrl },
                result.FilePath,
                result.SizeBytes,
                _time.GetUtcNow(),
                automatic);

            if (cts.IsCancellationRequested)
            {
                DeleteFiles(download);
                return;
            }

            await _repository.AddAsync(download, CancellationToken.None).ConfigureAwait(false);

            // Removed while the row was being written: undo it.
            bool removedMeanwhile;
            lock (_lock)
            {
                removedMeanwhile = cts.IsCancellationRequested;
                if (!removedMeanwhile)
                {
                    _downloaded[track.Id] = download;
                }
            }

            if (removedMeanwhile)
            {
                DeleteFiles(download);
                await _repository.RemoveAsync(track.Id, CancellationToken.None).ConfigureAwait(false);
                return;
            }

            outcome = DownloadState.Downloaded;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // Removed by the user, or the app is closing.
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"[Downloads] {track.Id} failed: {ex.Message}");
            lock (_lock)
            {
                _failed.Add(track.Id);
            }

            outcome = DownloadState.Failed;
        }
        finally
        {
            // Out of _running under the lock first, so RemoveAsync can no longer reach the source.
            lock (_lock)
            {
                _running.Remove(track.Id);
                _progress.Remove(track.Id);
                _automatic.Remove(track.Id);
            }

            cts.Dispose();
            Raise(track.Id, outcome);
            Pump();
        }
    }

    private static void DeleteFiles(DownloadedTrack download)
    {
        TryDelete(download.FilePath);
        if (IsOwnCover(download))
        {
            TryDelete(download.Track.ThumbnailUrl!);
        }
    }

    // A cover saved by the downloader: a local file named after the track, next to its audio.
    // Anything else (a web address, some other file) is never deleted or moved.
    private static bool IsOwnCover(DownloadedTrack download) =>
        download.Track.ThumbnailUrl is { } cover
        && Path.IsPathRooted(cover)
        && Path.GetFileNameWithoutExtension(cover) == download.Track.Id
        && string.Equals(Path.GetDirectoryName(cover), Path.GetDirectoryName(download.FilePath), StringComparison.Ordinal);

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"[Downloads] Could not delete {path}: {ex.Message}");
        }
    }

    private void Raise(string? trackId, DownloadState state, double progress = 0) =>
        Changed?.Invoke(this, new DownloadChangedEventArgs(trackId, state, progress));

    // Progress<T> would post to the UI thread's context; this reports directly, at most every whole percent.
    private sealed class Reporter(DownloadManager owner, string trackId) : IProgress<double>
    {
        private int _lastPercent = -1;

        public void Report(double value)
        {
            var percent = (int)(value * 100);
            if (percent == _lastPercent)
            {
                return;
            }

            _lastPercent = percent;
            lock (owner._lock)
            {
                owner._progress[trackId] = value;
            }

            owner.Raise(trackId, DownloadState.Downloading, value);
        }
    }
}
