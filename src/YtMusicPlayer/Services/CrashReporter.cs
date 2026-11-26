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

    private static void Save(Exception exception)
    {
        try
        {
            var report = new StringBuilder()
                .AppendLine(CultureInfo.InvariantCulture, $"Time: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}")
                .AppendLine(CultureInfo.InvariantCulture, $"App: {AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})")
                .AppendLine(CultureInfo.InvariantCulture, $"Device: {DeviceInfo.Current.Manufacturer} {DeviceInfo.Current.Model}, {DeviceInfo.Current.Platform} {DeviceInfo.Current.VersionString}")
                .AppendLine()
                .Append(exception)
                .ToString();

            File.WriteAllText(s_path, report);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Writing the report must never cause a second crash.
        }
    }
}
