using System.Globalization;
using System.Text;

namespace YtMusicPlayer.Services;

/// <summary>
/// Keeps the error that closed the app in a file, so it can be shared from Settings
/// (a crash on a phone otherwise leaves nothing to look at without a cable and adb).
/// </summary>
public static class CrashReporter
{
    private static readonly string s_path = Path.Combine(FileSystem.AppDataDirectory, "last-crash.txt");

    /// <summary>Path of the saved report, or null when there is none.</summary>
    public static string? ReportPath => File.Exists(s_path) ? s_path : null;

    /// <summary>When the saved crash happened (the file's time), or null.</summary>
    public static DateTime? ReportTime => ReportPath is { } path ? File.GetLastWriteTime(path) : null;

    /// <summary>Hooks the places where an unhandled .NET exception ends up. Call once, as early as possible.</summary>
    public static void Install()
    {
        // Any thread: the process is going down right after this.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                Save(ex);
            }
        };

#if ANDROID
        // On Android an exception that reaches Java (e.g. thrown in an event handler) comes here first.
        Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += (_, e) => Save(e.Exception);

        // A crash inside the runtime itself (a native signal) never reaches .NET, but Android
        // remembers why the process ended - pick that up on the next start.
        _ = Task.Run(SaveLastNativeCrash);
#endif
    }

    public static void Delete()
    {
        try
        {
            File.Delete(s_path);
        }
        catch (IOException)
        {
            // Nothing to do: the report simply stays.
        }
    }

    private static void Save(Exception exception) => Write(DateTimeOffset.Now, exception.ToString());

    private static void Write(DateTimeOffset time, string details)
    {
        try
        {
            var report = new StringBuilder()
                .AppendLine(CultureInfo.InvariantCulture, $"Time: {time:yyyy-MM-dd HH:mm:ss zzz}")
                .AppendLine(CultureInfo.InvariantCulture, $"App: {AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})")
                .AppendLine(CultureInfo.InvariantCulture, $"Device: {DeviceInfo.Current.Manufacturer} {DeviceInfo.Current.Model}, {DeviceInfo.Current.Platform} {DeviceInfo.Current.VersionString}")
                .AppendLine()
                .Append(details)
                .ToString();

            File.WriteAllText(s_path, report);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Writing the report must never cause a second crash.
        }
    }

#if ANDROID
    private const string SeenExitKey = "crash.lastSeenExit";

    // ApplicationExitInfo.REASON_CRASH_NATIVE and REASON_ANR.
    private const int ReasonCrashNative = 5;
    private const int ReasonAnr = 6;

    /// <summary>
    /// Saves the newest native crash or "not responding" kill that Android recorded since the last
    /// check (Android 11+). For a native crash Android 12+ also keeps the tombstone: a binary
    /// (protobuf) file with the signal, every thread's stack and the last log lines, turned into
    /// text by <see cref="Core.Diagnostics.TombstoneReader"/>.
    /// </summary>
    private static void SaveLastNativeCrash()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            return;
        }

        try
        {
            var context = Android.App.Application.Context;
            if (context.GetSystemService(Android.Content.Context.ActivityService) is not Android.App.ActivityManager manager)
            {
                return;
            }

            var seen = Preferences.Default.Get(SeenExitKey, 0L);
            var exits = manager.GetHistoricalProcessExitReasons(context.PackageName, 0, 10);
            if (exits.Count == 0)
            {
                return;
            }

            Preferences.Default.Set(SeenExitKey, exits.Max(e => e.Timestamp));
            var exit = exits
                .Where(e => e.Timestamp > seen && (int)e.Reason is ReasonCrashNative or ReasonAnr)
                .MaxBy(e => e.Timestamp);
            if (exit is null)
            {
                return;
            }

            var details = new StringBuilder()
                .AppendLine((int)exit.Reason == ReasonAnr ? "Not responding (ANR), reported by Android" : "Native crash, reported by Android")
                .AppendLine(CultureInfo.InvariantCulture, $"Description: {exit.Description}")
                .AppendLine(CultureInfo.InvariantCulture, $"Status: {exit.Status}, importance: {exit.Importance}")
                .AppendLine()
                .Append(TakeStallReport())
                .Append(ReadTrace(exit))
                .ToString();

            Write(DateTimeOffset.FromUnixTimeMilliseconds(exit.Timestamp).ToLocalTime(), details);
        }
        catch (Exception ex) when (ex is Java.Lang.Exception or IOException or UnauthorizedAccessException)
        {
            // Diagnostics only.
        }
    }

    // What the app's own watchdog saw while the main thread was stuck (see MainThreadWatchdog):
    // first in the report, it is the more telling part.
    private static string TakeStallReport()
    {
        var path = MainThreadWatchdog.StallFile;
        if (!File.Exists(path))
        {
            return string.Empty;
        }

        var text = File.ReadAllText(path);
        File.Delete(path);
        return "=== The app's watchdog ===" + Environment.NewLine + text + Environment.NewLine
            + "=== Android's report ===" + Environment.NewLine;
    }

    private static string ReadTrace(Android.App.ApplicationExitInfo exit)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            return string.Empty;
        }

        using var stream = exit.TraceInputStream;
        if (stream is null)
        {
            return "(no trace kept)";
        }

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var bytes = buffer.ToArray();
        return (int)exit.Reason == ReasonAnr
            ? Encoding.UTF8.GetString(bytes)
            : Core.Diagnostics.TombstoneReader.Read(bytes) ?? ReadableParts(bytes);
    }

    /// <summary>Runs of printable characters (like the "strings" tool), one per line, in file order.</summary>
    internal static string ReadableParts(ReadOnlySpan<byte> bytes, int minLength = 4, int maxLines = 600)
    {
        var lines = new StringBuilder();
        var count = 0;
        var start = -1;
        for (var i = 0; i <= bytes.Length && count < maxLines; i++)
        {
            var printable = i < bytes.Length && bytes[i] is >= 0x20 and < 0x7F;
            if (printable)
            {
                if (start < 0)
                {
                    start = i;
                }

                continue;
            }

            if (start >= 0 && i - start >= minLength)
            {
                lines.AppendLine(Encoding.ASCII.GetString(bytes[start..i]));
                count++;
            }

            start = -1;
        }

        return lines.ToString();
    }
#endif
}
