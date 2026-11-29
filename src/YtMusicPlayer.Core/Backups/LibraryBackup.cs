using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Sync;

namespace YtMusicPlayer.Core.Backups;

/// <summary>What a backup file holds; written into it as <c>backup.json</c>.</summary>
public sealed record BackupManifest
{
    public int FormatVersion { get; init; } = LibraryBackup.CurrentFormatVersion;

    public DateTime CreatedAtUtc { get; init; }

    /// <summary>Version of the app that made the file.</summary>
    public string AppVersion { get; init; } = string.Empty;

    public int Likes { get; init; }

    public int Playlists { get; init; }

    public int Plays { get; init; }

    /// <summary>The history months in the file ("yyyy-MM").</summary>
    public IReadOnlyList<string> Months { get; init; } = [];
}

/// <summary>What restoring a backup changed.</summary>
public sealed record BackupRestoreResult(BackupManifest Manifest, bool LibraryChanged, int PlaysAdded)
{
    public bool ChangedAnything => LibraryChanged || PlaysAdded > 0;
}

/// <summary>The file is not a backup of this app, is damaged, or comes from a newer app version.</summary>
public sealed class LibraryBackupException : Exception
{
    public LibraryBackupException()
    {
    }

    public LibraryBackupException(string message)
        : base(message)
    {
    }

    public LibraryBackupException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>True when the file was made by a newer version of the app.</summary>
    public bool IsFromNewerVersion { get; init; }
}

/// <summary>
/// Everything the user built up - likes, own playlists, the whole listening history (which the
/// recommendations are worked out from), search history and synced settings - in one ordinary zip
/// file that can be kept anywhere, independent of the cloud sync.
/// </summary>
/// <remarks>
/// <para>The file holds the same data, in the same JSON, as the sync files: <c>library.json</c> and
/// one <c>history/yyyy-MM.json</c> per month, plus <c>backup.json</c> describing it. So a backup
/// is readable without the app, and restoring reuses the tested sync merge.</para>
/// <para>Restoring <em>merges</em>: what is missing comes back and nothing newer is overwritten.
/// Something deleted after the backup was made stays deleted (the deletion is remembered), and plays
/// are only ever added, never duplicated.</para>
/// </remarks>
public static class LibraryBackup
{
    public const int CurrentFormatVersion = 1;

    /// <summary>File name extension, without the dot.</summary>
    public const string Extension = "zip";

    private const string ManifestEntry = "backup.json";
    private const string LibraryEntry = "library.json";
    private const string HistoryFolder = "history/";

    /// <summary>A file name like "YtMusicPlayer-backup-2026-11-29.zip".</summary>
    public static string FileName(DateTime localTime) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"YtMusicPlayer-backup-{localTime:yyyy-MM-dd}.{Extension}");

    /// <summary>Writes the whole local library to <paramref name="output"/> as a zip file.</summary>
    public static async Task<BackupManifest> WriteAsync(
        ILibrarySyncRepository repository,
        Stream output,
        string appVersion,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        var library = await repository.ExportAsync(cancellationToken).ConfigureAwait(false);
        var counts = await repository.GetHistoryMonthCountsAsync(cancellationToken).ConfigureAwait(false);
        var months = counts.Where(c => c.Value > 0).Select(c => c.Key).Order(StringComparer.Ordinal).ToList();

        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            await WriteEntryAsync(zip, LibraryEntry, LibrarySnapshotSerializer.ToJson(library), cancellationToken).ConfigureAwait(false);

            var plays = 0;
            foreach (var month in months)
            {
                var history = await repository.ExportHistoryMonthAsync(month, cancellationToken).ConfigureAwait(false);
                plays += history.Plays.Count;
                await WriteEntryAsync(zip, HistoryFolder + month + ".json", LibrarySnapshotSerializer.ToJson(history), cancellationToken).ConfigureAwait(false);
            }

            var manifest = new BackupManifest
            {
                CreatedAtUtc = nowUtc,
                AppVersion = appVersion,
                Likes = library.Likes.Count,
                Playlists = library.Playlists.Count,
                Plays = plays,
                Months = months,
            };

            // Last, so a file cut short (full disk, app killed) has no manifest and is refused on restore.
            await WriteEntryAsync(zip, ManifestEntry, JsonSerializer.Serialize(manifest, BackupJsonContext.Default.BackupManifest), cancellationToken).ConfigureAwait(false);
            return manifest;
        }
    }

    /// <summary>Reads only the description of a backup file.</summary>
    /// <exception cref="LibraryBackupException">Not a usable backup.</exception>
    public static BackupManifest ReadManifest(Stream input)
    {
        using var zip = Open(input);
        return ReadManifest(zip);
    }

    /// <summary>Merges a backup file into the local library.</summary>
    /// <exception cref="LibraryBackupException">Not a usable backup; nothing was changed.</exception>
    public static async Task<BackupRestoreResult> RestoreAsync(
        ILibrarySyncRepository repository,
        Stream input,
        CancellationToken cancellationToken = default)
    {
        using var zip = Open(input);
        var manifest = ReadManifest(zip);

        // Everything is read and checked first, so a damaged file changes nothing.
        LibrarySnapshot library;
        var history = new List<HistoryMonthSnapshot>();
        try
        {
            library = LibrarySnapshotSerializer.FromJson(ReadEntry(zip, LibraryEntry)
                ?? throw new LibraryBackupException("The backup has no library."));

            foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith(HistoryFolder, StringComparison.Ordinal) && e.Length > 0))
            {
                history.Add(LibrarySnapshotSerializer.HistoryFromJson(ReadEntry(entry)));
            }
        }
        catch (JsonException ex)
        {
            throw new LibraryBackupException("The backup is damaged.", ex);
        }
        catch (InvalidDataException ex)
        {
            throw new LibraryBackupException("The backup is damaged.", ex);
        }
        catch (LibrarySyncException ex)
        {
            throw new LibraryBackupException(ex.Message, ex) { IsFromNewerVersion = true };
        }

        // Old (version 1) library files still carry plays: they are merged as history too.
        var changed = await repository.MergeAsync(library with { History = [] }, cancellationToken).ConfigureAwait(false);
        var added = 0;
        foreach (var month in history.OrderBy(h => h.Month, StringComparer.Ordinal))
        {
            added += await repository.MergeHistoryMonthAsync(month, cancellationToken).ConfigureAwait(false);
        }

        return new BackupRestoreResult(manifest, changed, added);
    }

    private static ZipArchive Open(Stream input)
    {
        try
        {
            return new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException ex)
        {
            throw new LibraryBackupException("The file is not a backup (not a zip file).", ex);
        }
    }

    private static BackupManifest ReadManifest(ZipArchive zip)
    {
        BackupManifest? manifest;
        try
        {
            var json = ReadEntry(zip, ManifestEntry)
                ?? throw new LibraryBackupException("The file is not a backup of this app, or it was not written completely.");
            manifest = JsonSerializer.Deserialize(json, BackupJsonContext.Default.BackupManifest);
        }
        catch (JsonException ex)
        {
            throw new LibraryBackupException("The backup is damaged.", ex);
        }
        catch (InvalidDataException ex)
        {
            throw new LibraryBackupException("The backup is damaged.", ex);
        }

        if (manifest is null)
        {
            throw new LibraryBackupException("The backup is damaged.");
        }

        if (manifest.FormatVersion > CurrentFormatVersion)
        {
            throw new LibraryBackupException($"The backup was made by a newer version of the app (format {manifest.FormatVersion}).")
            {
                IsFromNewerVersion = true,
            };
        }

        return manifest with { AppVersion = manifest.AppVersion ?? string.Empty, Months = manifest.Months ?? [] };
    }

    private static async Task WriteEntryAsync(ZipArchive zip, string name, string text, CancellationToken cancellationToken)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        var stream = entry.Open();
        await using (stream.ConfigureAwait(false))
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        }
    }

    private static string? ReadEntry(ZipArchive zip, string name) =>
        zip.GetEntry(name) is { } entry ? ReadEntry(entry) : null;

    private static string ReadEntry(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(BackupManifest))]
internal sealed partial class BackupJsonContext : JsonSerializerContext
{
}
