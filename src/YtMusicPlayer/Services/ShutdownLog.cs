namespace YtMusicPlayer.Services;

/// <summary>
/// Notes each step of closing the app in shutdown.log (next to last-crash.txt), so a step that hangs
/// can be found: the last line written is the step that never finished.
/// </summary>
internal static class ShutdownLog
{
    private static readonly string s_path = Path.Combine(FileSystem.AppDataDirectory, "shutdown.log");
    private static readonly Lock s_lock = new();

    public static void Start()
    {
        lock (s_lock)
        {
            TryWrite(() => File.WriteAllText(s_path, $"{DateTime.Now:O} closing{Environment.NewLine}"));
        }
    }

    public static void Write(string step)
    {
        lock (s_lock)
        {
            TryWrite(() => File.AppendAllText(s_path, $"{DateTime.Now:HH:mm:ss.fff} {step}{Environment.NewLine}"));
        }
    }

    private static void TryWrite(Action write)
    {
        try
        {
            write();
        }
        catch (IOException)
        {
            // Diagnostics only: a failed write must never break closing the app.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
