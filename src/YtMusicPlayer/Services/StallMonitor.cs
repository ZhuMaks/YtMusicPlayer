using System.Diagnostics;

namespace YtMusicPlayer.Services;

/// <summary>A moment the interface did not respond: when, for how long, on which page.</summary>
public sealed record StallRecord(DateTime At, int Milliseconds, string Page);

/// <summary>
/// Notes every moment the interface stopped responding for longer than <see cref="Threshold"/>,
/// for the Diagnostics part of Settings: a measurement instead of a guess when the app feels slow.
/// </summary>
/// <remarks>
/// A background thread hands a tiny job to the UI thread every 50 ms and measures how long it waited
/// to be run: a long wait means the UI thread was busy (layout, a heavy page, a collection by the
/// garbage collector) and could not draw or react to touch meanwhile. The page is read inside that
/// job, on the UI thread, so it names the page that was on screen.
/// Off by default: the extra job twenty times a second is cheap but not free.
/// </remarks>
public sealed class StallMonitor
{
    public static readonly TimeSpan Threshold = TimeSpan.FromMilliseconds(100);

    private const string EnabledKey = "diagnostics.stalls";
    private const int MaxRecords = 200;
    private static readonly TimeSpan s_interval = TimeSpan.FromMilliseconds(50);

    private readonly List<StallRecord> _records = [];
    private readonly Lock _lock = new();
    private Thread? _thread;
    private volatile bool _running;
    private string _page = string.Empty;

    public StallMonitor()
    {
        if (Preferences.Default.Get(EnabledKey, false))
        {
            Start();
        }
    }

    /// <summary>Raised (on a worker thread) after a new freeze was noted or the list was cleared.</summary>
    public event EventHandler? Changed;

    /// <summary>On / off (a setting, kept on this device).</summary>
    public bool IsEnabled
    {
        get => _running;
        set
        {
            if (value == _running)
            {
                return;
            }

            Preferences.Default.Set(EnabledKey, value);
            if (value)
            {
                Start();
            }
            else
            {
                _running = false;
            }
        }
    }

    /// <summary>The noted freezes, oldest first (at most the last 200).</summary>
    public IReadOnlyList<StallRecord> Records
    {
        get
        {
            lock (_lock)
            {
                return [.. _records];
            }
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _records.Clear();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Start()
    {
        if (Application.Current?.Dispatcher is not { } dispatcher)
        {
            return;
        }

        _running = true;
        _thread = new Thread(() => Watch(dispatcher)) { IsBackground = true, Name = "StallMonitor" };
        _thread.Start();
    }

    private void Watch(IDispatcher dispatcher)
    {
        using var answered = new ManualResetEventSlim();
        var clock = Stopwatch.StartNew();
        while (_running)
        {
            answered.Reset();
            var sent = clock.Elapsed;
            dispatcher.Dispatch(() =>
            {
                _page = Shell.Current?.CurrentState?.Location?.OriginalString ?? string.Empty;
                answered.Set();
            });
            answered.Wait();

            var waited = clock.Elapsed - sent;
            if (waited > Threshold)
            {
                Note(new StallRecord(DateTime.Now - waited, (int)waited.TotalMilliseconds, _page));
            }

            Thread.Sleep(s_interval);
        }
    }

    private void Note(StallRecord record)
    {
        lock (_lock)
        {
            _records.Add(record);
            if (_records.Count > MaxRecords)
            {
                _records.RemoveAt(0);
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
