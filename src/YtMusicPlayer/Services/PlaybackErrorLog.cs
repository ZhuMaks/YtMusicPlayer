using System.Globalization;

namespace YtMusicPlayer.Services;

/// <summary>
/// The technical reasons of the last playback failures, in a small text file. The player shows a
/// friendly "track unavailable"; when YouTube changes something, the real reason (which request
/// failed, with which answer) is what tells how to fix it. Shown and copied with the diagnostics.
/// </summary>
public static class PlaybackErrorLog
{
    private const int Keep = 30;
    private static readonly string s_path = Path.Combine(FileSystem.AppDataDirectory, "playback-errors.log");
    private static readonly Lock s_lock = new();

    public static void Add(string trackId, Exception error)
    {
        var line = string.Create(CultureInfo.InvariantCulture,
            $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {trackId}  {error.GetType().Name}: {Flatten(error)}");
        try
        {
            lock (s_lock)
            {
                var lines = File.Exists(s_path) ? File.ReadAllLines(s_path).ToList() : [];
                lines.Add(line);
                File.WriteAllLines(s_path, lines.TakeLast(Keep));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Diagnostics only.
        }
    }

    /// <summary>The kept lines, oldest first.</summary>
    public static IReadOnlyList<string> Read()
    {
        try
        {
            lock (s_lock)
            {
                return File.Exists(s_path) ? File.ReadAllLines(s_path) : [];
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static void Clear()
    {
        try
        {
            lock (s_lock)
            {
                File.Delete(s_path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    // The message of every inner exception too (the HTTP status is often in the inner one), on one line.
    private static string Flatten(Exception error)
    {
        var parts = new List<string>();
        for (var e = error; e is not null && parts.Count < 4; e = e.InnerException)
        {
            parts.Add(e.Message.ReplaceLineEndings(" "));
        }

        return string.Join(" <- ", parts);
    }
}
