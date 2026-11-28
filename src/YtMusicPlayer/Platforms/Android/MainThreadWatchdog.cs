using System.Text;
using System.Text.RegularExpressions;
using Android.OS;

namespace YtMusicPlayer;

/// <summary>
/// Notices when the main thread stops responding and writes down why, before Android closes the
/// app as "not responding" (after 5 s).
/// </summary>
/// <remarks>
/// Android's own ANR report shows only where the main thread happened to be at one moment. When
/// the thread is not stuck in one place but drowning in a flood of small jobs, that says little.
/// So a background thread checks four times a second that the main thread still answers, and after
/// 2.5 s of silence saves the main thread's queue - which jobs are waiting and who posted them -
/// with its current stack, to <see cref="StallFile"/>. The crash report adds it to the ANR report.
/// </remarks>
internal static partial class MainThreadWatchdog
{
    private static readonly TimeSpan s_interval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan s_stallAfter = TimeSpan.FromMilliseconds(2500);
    private const int MaxQueueLines = 150;

    /// <summary>Where the last stall is written down (read and deleted by the crash report).</summary>
    public static string StallFile { get; } = Path.Combine(FileSystem.AppDataDirectory, "main-thread-stall.txt");

    public static void Start()
    {
        var mainLooper = Looper.MainLooper;
        if (mainLooper is null)
        {
            return;
        }

        var handler = new Handler(mainLooper);
        new Thread(() => Watch(handler, mainLooper)) { IsBackground = true, Name = "MainThreadWatchdog" }.Start();
    }

    private static void Watch(Handler handler, Looper mainLooper)
    {
        using var answered = new ManualResetEventSlim();
        while (true)
        {
            answered.Reset();
            handler.Post(answered.Set);
            if (!answered.Wait(s_stallAfter))
            {
                Save(mainLooper);

                // One report per stall: wait for the thread to come back before watching again.
                answered.Wait();
            }

            Thread.Sleep(s_interval);
        }
    }

    private static void Save(Looper mainLooper)
    {
        try
        {
            var printer = new LinesPrinter();
            mainLooper.Dump(printer, string.Empty);

            var report = new StringBuilder()
                .AppendLine($"Main thread did not answer for {s_stallAfter.TotalSeconds:0.#} s at {DateTimeOffset.Now:HH:mm:ss.fff}")
                .AppendLine()
                .AppendLine("Waiting jobs by who posted them:");
            foreach (var group in printer.Lines
                .Select(line => PostedBy().Match(line))
                .Where(m => m.Success)
                .GroupBy(m => m.Groups["who"].Value)
                .OrderByDescending(g => g.Count())
                .Take(20))
            {
                report.AppendLine($"  {group.Count(),6}  {group.Key}");
            }

            report.AppendLine().AppendLine("Main thread stack now:");
            foreach (var frame in mainLooper.Thread?.GetStackTrace() ?? [])
            {
                report.AppendLine($"  at {frame}");
            }

            report.AppendLine().AppendLine($"Main queue (first {MaxQueueLines} lines of {printer.Lines.Count}):");
            foreach (var line in printer.Lines.Take(MaxQueueLines))
            {
                report.AppendLine(line);
            }

            File.WriteAllText(StallFile, report.ToString());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Java.Lang.Exception)
        {
            // Diagnostics only.
        }
    }

    // A queued message prints as "{ when=-3s what=0 target=android.os.Handler callback=x.y.Z }".
    [GeneratedRegex(@"(?:callback=(?<who>[\w.$]+))|(?:target=(?<who>[\w.$]+)(?!.*callback=))")]
    private static partial Regex PostedBy();

    private sealed class LinesPrinter : Java.Lang.Object, Android.Util.IPrinter
    {
        public List<string> Lines { get; } = [];

        public void Println(string? x)
        {
            if (x is not null)
            {
                Lines.Add(x);
            }
        }
    }
}
