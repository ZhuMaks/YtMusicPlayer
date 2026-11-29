using System.Globalization;
using YtMusicPlayer.Core.Abstractions;

namespace YtMusicPlayer.Core.Backups;

/// <summary>A backup file kept by <see cref="AutoBackup"/>.</summary>
public sealed record BackupFile(string Path, DateTime CreatedAtUtc, long Bytes);

/// <summary>
/// Writes a backup of the library into a folder of the app once a week and keeps the last few,
/// so a bad sync, a bug or a mistake can be undone even weeks later.
/// </summary>
/// <remarks>
/// Files are named "auto-yyyy-MM-dd-HHmmss.zip" (UTC); the date in the name, not the file time, says
/// how old a backup is, so copying the folder somewhere else keeps the order.
/// </remarks>
public sealed class AutoBackup
{
    public static readonly TimeSpan Interval = TimeSpan.FromDays(7);

    /// <summary>How many automatic backups are kept (about five weeks).</summary>
    public const int Keep = 5;

    private const string Prefix = "auto-";
    private const string StampFormat = "yyyy-MM-dd-HHmmss";

    private readonly ILibrarySyncRepository _repository;
    private readonly TimeProvider _time;
    private readonly string _appVersion;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public AutoBackup(string folder, ILibrarySyncRepository repository, TimeProvider time, string appVersion)
    {
        Folder = folder;
        _repository = repository;
        _time = time;
        _appVersion = appVersion;
    }

    public string Folder { get; }

    /// <summary>The kept backups, newest first.</summary>
    public IReadOnlyList<BackupFile> List()
    {
        if (!Directory.Exists(Folder))
        {
            return [];
        }

        return new DirectoryInfo(Folder)
            .EnumerateFiles(Prefix + "*." + LibraryBackup.Extension)
            .Select(f => TryParse(f.Name) is { } created ? new BackupFile(f.FullName, created, f.Length) : null)
            .OfType<BackupFile>()
            .OrderByDescending(f => f.CreatedAtUtc)
            .ToList();
    }

    /// <summary>When the newest backup was made, or null when there is none.</summary>
    public DateTime? LastBackupUtc => List().FirstOrDefault()?.CreatedAtUtc;

    /// <summary>True when the newest backup is older than <see cref="Interval"/> (or there is none).</summary>
    public bool IsDue => LastBackupUtc is not { } last || _time.GetUtcNow().UtcDateTime - last >= Interval;

    /// <summary>Makes a backup if one is due. Returns the new file, or null when none was needed.</summary>
    public async Task<BackupFile?> RunIfDueAsync(CancellationToken cancellationToken = default) =>
        IsDue ? await RunAsync(cancellationToken).ConfigureAwait(false) : null;

    /// <summary>Makes a backup now and removes the oldest ones beyond <see cref="Keep"/>.</summary>
    public async Task<BackupFile> RunAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(Folder);
            var now = _time.GetUtcNow().UtcDateTime;
            var path = Path.Combine(Folder, Prefix + now.ToString(StampFormat, CultureInfo.InvariantCulture) + "." + LibraryBackup.Extension);

            // Written next to the final name first: a backup cut short never replaces a good one.
            var temporary = path + ".tmp";
            var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None);
            await using (stream.ConfigureAwait(false))
            {
                await LibraryBackup.WriteAsync(_repository, stream, _appVersion, now, cancellationToken).ConfigureAwait(false);
            }

            File.Move(temporary, path, overwrite: true);

            foreach (var old in List().Skip(Keep))
            {
                TryDelete(old.Path);
            }

            return new BackupFile(path, now, new FileInfo(path).Length);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static DateTime? TryParse(string fileName)
    {
        var stamp = Path.GetFileNameWithoutExtension(fileName);
        if (!stamp.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        return DateTime.TryParseExact(stamp[Prefix.Length..], StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var created)
            ? created
            : null;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Kept for now; the next backup tries again.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
