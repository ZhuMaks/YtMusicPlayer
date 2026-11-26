using YtMusicPlayer.Core.Downloads;

namespace YtMusicPlayer.Services;

/// <summary>
/// Runs the smart cache: its settings (this device only), and when to update it - a little after
/// start, when Wi-Fi comes back, and every half hour. It downloads over Wi-Fi only, always.
/// </summary>
public sealed class SmartCacheScheduler : IDisposable
{
    private const string EnabledKey = "smart-cache.enabled";
    private const string LimitKey = "smart-cache.limit-mb";

    private static readonly TimeSpan s_firstRun = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_period = TimeSpan.FromMinutes(30);

    private readonly SmartCache _cache;
    private readonly SemaphoreSlim _running = new(1, 1);
    private readonly Timer _timer;

    public SmartCacheScheduler(SmartCache cache)
    {
        _cache = cache;
        _cache.IsEnabled = Preferences.Default.Get(EnabledKey, true);
        _cache.LimitBytes = Preferences.Default.Get(LimitKey, 1024L) * 1024 * 1024;

        // Not right at start: the first seconds belong to the home page and the first track.
        _timer = new Timer(_ => Run(), null, s_firstRun, s_period);
        Connectivity.Current.ConnectivityChanged += OnConnectivityChanged;
    }

    /// <summary>Choices for the space limit, in megabytes.</summary>
    public static IReadOnlyList<long> LimitChoicesMb { get; } = new long[] { 500, 1024, 2048, 5120 };

    public bool IsEnabled
    {
        get => _cache.IsEnabled;
        set
        {
            _cache.IsEnabled = value;
            Preferences.Default.Set(EnabledKey, value);
            Run();
        }
    }

    public long LimitMb
    {
        get => _cache.LimitBytes / (1024 * 1024);
        set
        {
            _cache.LimitBytes = value * 1024 * 1024;
            Preferences.Default.Set(LimitKey, value);
            Run();
        }
    }

    public void Dispose()
    {
        Connectivity.Current.ConnectivityChanged -= OnConnectivityChanged;
        _timer.Dispose();
    }

    // Ethernet counts as Wi-Fi: what matters is "not mobile data".
    private static bool IsOnWifi =>
        Connectivity.Current.NetworkAccess == NetworkAccess.Internet
        && Connectivity.Current.ConnectionProfiles.Any(p => p is ConnectionProfile.WiFi or ConnectionProfile.Ethernet);

    private void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs e)
    {
        if (IsOnWifi)
        {
            Run();
        }
    }

    private void Run() => _ = RunAsync();

    private async Task RunAsync()
    {
        // One update at a time; a request during an update is covered by it.
        if (!await _running.WaitAsync(0))
        {
            return;
        }

        try
        {
            await _cache.RefreshAsync(IsOnWifi);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"[SmartCache] {ex.Message}");
        }
        finally
        {
            _running.Release();
        }
    }
}
