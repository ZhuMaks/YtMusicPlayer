using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using YtMusicPlayer.Core.Abstractions;

namespace YtMusicPlayer.Services;

/// <summary>
/// YouTube view counts for the track rows ("Alphaville · 123M views"), so lists show at a glance
/// what is popular. One app-wide instance in Application.Resources, bound by the row templates.
/// </summary>
/// <remarks>
/// Counts come from two places: a search hands over the counts of all its results at once
/// (<see cref="Remember"/>), and any other row asks for its own when it is shown
/// (<see cref="Get"/>) - at most two requests at a time, and on a phone only over Wi-Fi.
/// Known counts are kept on disk for a week.
/// <see cref="Version"/> changes when new counts arrived; the rows bind to it and read their count
/// again. Never while the user scrolls: a row whose text changes is measured again, and on a phone
/// that relaid the page mid-scroll (the list stuttered) - so new counts wait for a quiet moment
/// and then all appear at once.
/// </remarks>
public sealed class ViewCounts : INotifyPropertyChanged
{
    private const int MaxParallel = 2;
    private static readonly TimeSpan s_quietBeforeShowing = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan s_keepFor = TimeSpan.FromDays(7);
    private static readonly PropertyChangedEventArgs s_versionChanged = new(nameof(Version));

    private readonly IVideoStatsService _stats;
    private readonly string _path = Path.Combine(FileSystem.AppDataDirectory, "views.txt");
    private readonly ConcurrentDictionary<string, (long Count, DateOnly Day)> _known = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _asked = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _slots = new(MaxParallel);
    private int _notifyQueued;
    private int _saveQueued;

    public ViewCounts(IVideoStatsService stats)
    {
        _stats = stats;
        _ = Task.Run(Load);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Changes when counts arrived; bound by the rows, so they ask again.</summary>
    public int Version { get; private set; }

    /// <summary>The count of a track, or null for now (then it is fetched in the background if allowed).</summary>
    public long? Get(string trackId)
    {
        if (_known.TryGetValue(trackId, out var known))
        {
            return known.Count;
        }

        if (CanFetch() && _asked.TryAdd(trackId, 0))
        {
            _ = FetchAsync(trackId);
        }

        return null;
    }

    /// <summary>Counts found elsewhere (a search page), so their rows need no request of their own.</summary>
    public void Remember(IReadOnlyDictionary<string, long> counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        if (counts.Count == 0)
        {
            return;
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var (id, count) in counts)
        {
            _known[id] = (count, today);
        }

        Changed();
    }

    // Phones only on Wi-Fi: a long list would otherwise cost mobile data for a nice-to-have.
    private static bool CanFetch() =>
        DeviceInfo.Platform != DevicePlatform.Android
        || Connectivity.Current.ConnectionProfiles.Any(p => p is ConnectionProfile.WiFi or ConnectionProfile.Ethernet);

    private async Task FetchAsync(string trackId)
    {
        // A moment's patience: a search hands over the counts of all its results right after its
        // rows appear, and a row only scrolled past is not worth a request.
        await Task.Delay(1200).ConfigureAwait(false);
        if (_known.ContainsKey(trackId))
        {
            return;
        }

        await _slots.WaitAsync().ConfigureAwait(false);
        try
        {
            if (await _stats.GetViewCountAsync(trackId).ConfigureAwait(false) is { } count)
            {
                _known[trackId] = (count, DateOnly.FromDateTime(DateTime.UtcNow));
                Changed();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Unavailable video, no network: the row simply shows no count.
        }
        finally
        {
            _slots.Release();
        }
    }

    // Many counts arrive close together: the rows are told once, a moment later and only when the
    // user is not scrolling; the file is written a few seconds later still.
    private void Changed()
    {
        if (Interlocked.Exchange(ref _notifyQueued, 1) == 0)
        {
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                await Task.Delay(400);
                await ScrollActivity.WaitForQuietAsync(s_quietBeforeShowing);
                Interlocked.Exchange(ref _notifyQueued, 0);
                Version++;
                PropertyChanged?.Invoke(this, s_versionChanged);
            });
        }

        if (Interlocked.Exchange(ref _saveQueued, 1) == 0)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                Interlocked.Exchange(ref _saveQueued, 0);
                Save();
            });
        }
    }

    // A plain "id<TAB>count<TAB>day" text file: no JSON reflection, so trimming can't break it.
    private void Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            var oldest = DateOnly.FromDateTime(DateTime.UtcNow - s_keepFor);
            foreach (var line in File.ReadLines(_path))
            {
                var parts = line.Split('\t');
                if (parts.Length == 3
                    && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var count)
                    && DateOnly.TryParseExact(parts[2], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                    && day >= oldest)
                {
                    _known.TryAdd(parts[0], (count, day));
                }
            }

            Changed();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Only a cache: start empty.
        }
    }

    private void Save()
    {
        try
        {
            var lines = _known.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Key}\t{p.Value.Count}\t{p.Value.Day:yyyy-MM-dd}"));
            File.WriteAllLines(_path + ".tmp", lines);
            File.Move(_path + ".tmp", _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Only a cache.
        }
    }
}
