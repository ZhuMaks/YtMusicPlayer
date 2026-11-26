using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Downloads;

/// <summary>
/// Keeps what the user listens to most on the device by itself, within a space limit: repeat
/// favourites then start at once and cost no mobile data.
/// </summary>
/// <remarks>
/// Candidates, in order: tracks played at least <see cref="MinPlays"/> times in the last
/// <see cref="Window"/> (most played first), then liked tracks. As many as fit the limit are kept;
/// its own downloads that no longer make the cut are removed. Downloads made by the user are
/// never touched and do not count against the limit.
/// </remarks>
public sealed class SmartCache
{
    public const int MinPlays = 3;
    public static readonly TimeSpan Window = TimeSpan.FromDays(60);

    // A typical track (Opus ~160 kbps, ~4 min) for tracks whose size is not known before downloading.
    private const long EstimatedTrackBytes = 5 * 1024 * 1024;
    private const int MaxCandidates = 1000;

    private readonly DownloadManager _downloads;
    private readonly ILibraryRepository _library;
    private readonly TimeProvider _time;

    public SmartCache(DownloadManager downloads, ILibraryRepository library, TimeProvider time)
    {
        _downloads = downloads;
        _library = library;
        _time = time;
    }

    public bool IsEnabled { get; set; }

    /// <summary>Space the smart cache may use.</summary>
    public long LimitBytes { get; set; } = 1024L * 1024 * 1024;

    /// <summary>
    /// Brings the cache up to date: removes what dropped out, queues what is missing.
    /// </summary>
    /// <param name="canDownload">False on mobile data: then only removes, downloads wait for Wi-Fi.</param>
    /// <returns>How many tracks were queued.</returns>
    public async Task<int> RefreshAsync(bool canDownload, CancellationToken cancellationToken = default)
    {
        await _downloads.InitializeAsync().ConfigureAwait(false);
        var automatic = _downloads.GetDownloaded().Where(d => d.IsAutomatic).ToList();

        // Switched off: give the space back.
        if (!IsEnabled)
        {
            foreach (var download in automatic)
            {
                await _downloads.RemoveAsync(download.Track.Id).ConfigureAwait(false);
            }

            return 0;
        }

        var wanted = await PickAsync(cancellationToken).ConfigureAwait(false);
        var wantedIds = wanted.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var download in automatic.Where(d => !wantedIds.Contains(d.Track.Id)))
        {
            await _downloads.RemoveAsync(download.Track.Id).ConfigureAwait(false);
        }

        if (!canDownload)
        {
            return 0;
        }

        var missing = wanted.Where(t => _downloads.GetState(t.Id) is DownloadState.None).ToList();
        return _downloads.Enqueue(missing, automatic: true);
    }

    // The candidates that fit the limit, best first.
    private async Task<List<Track>> PickAsync(CancellationToken cancellationToken)
    {
        var since = _time.GetUtcNow() - Window;
        var played = await _library.GetMostPlayedAsync(since, MaxCandidates, cancellationToken).ConfigureAwait(false);
        var liked = await _library.GetLikedTracksAsync(cancellationToken).ConfigureAwait(false);

        var candidates = played.Where(p => p.PlayCount >= MinPlays).Select(p => p.Track)
            .Concat(liked)
            .DistinctBy(t => t.Id, StringComparer.Ordinal);

        var onDevice = _downloads.GetDownloaded().ToDictionary(d => d.Track.Id, StringComparer.Ordinal);
        var picked = new List<Track>();
        long used = 0;
        foreach (var track in candidates)
        {
            onDevice.TryGetValue(track.Id, out var download);

            // The user's own downloads are already on the device and cost the cache nothing.
            if (download is { IsAutomatic: false })
            {
                continue;
            }

            var size = download?.SizeBytes ?? EstimatedTrackBytes;
            if (used + size > LimitBytes)
            {
                break;
            }

            used += size;
            picked.Add(track);
        }

        return picked;
    }
}
