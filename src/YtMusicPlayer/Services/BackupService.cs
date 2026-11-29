using CommunityToolkit.Maui.Storage;
using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Backups;
using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.Messages;

namespace YtMusicPlayer.Services;

/// <summary>
/// Backups of the library on this device (see <see cref="LibraryBackup"/>): a weekly automatic copy
/// in the app's folder, saving a copy to a file the user picks, and restoring from either.
/// </summary>
public sealed class BackupService
{
    private static readonly TimeSpan s_firstCheckDelay = TimeSpan.FromMinutes(1);

    private static readonly FilePickerFileType s_zipFiles = new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        // File managers name zip files differently; octet-stream covers those that don't know the type.
        [DevicePlatform.Android] = ["application/zip", "application/x-zip-compressed", "application/octet-stream"],
        [DevicePlatform.WinUI] = [".zip"],
    });

    private readonly ILibrarySyncRepository _repository;
    private readonly LibrarySyncService _sync;
    private readonly TimeProvider _time;

    public BackupService(ILibrarySyncRepository repository, LibrarySyncService sync, TimeProvider time)
    {
        _repository = repository;
        _sync = sync;
        _time = time;
        Automatic = new AutoBackup(Path.Combine(FileSystem.AppDataDirectory, "backups"), repository, time, AppInfo.Current.VersionString);
    }

    public AutoBackup Automatic { get; }

    /// <summary>Raised (on any thread) after an automatic copy was made.</summary>
    public event EventHandler? AutomaticBackupMade;

    /// <summary>A minute after the app starts, makes the weekly copy if it is due. Never throws.</summary>
    public async Task StartAsync()
    {
        try
        {
            await Task.Delay(s_firstCheckDelay).ConfigureAwait(false);
            if (await Task.Run(() => Automatic.RunIfDueAsync()).ConfigureAwait(false) is not null)
            {
                AutomaticBackupMade?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            System.Diagnostics.Debug.WriteLine($"[Backup] Automatic backup failed: {ex}");
        }
    }

    /// <summary>Lets the user save a copy of the library to a file. Returns false when cancelled.</summary>
    /// <exception cref="Exception">Saving failed.</exception>
    public async Task<bool> ExportAsync(CancellationToken cancellationToken = default)
    {
        var file = new MemoryStream();
        await using (file.ConfigureAwait(false))
        {
            var now = _time.GetUtcNow();
            await Task.Run(() => LibraryBackup.WriteAsync(_repository, file, AppInfo.Current.VersionString, now.UtcDateTime, cancellationToken), cancellationToken)
                .ConfigureAwait(true);
            file.Position = 0;

            var result = await FileSaver.Default.SaveAsync(LibraryBackup.FileName(now.LocalDateTime), file, cancellationToken).ConfigureAwait(true);
            if (result.IsSuccessful)
            {
                return true;
            }

            // Closing the picker is reported as an exception too: that is not a failure.
            if (result.Exception is null or OperationCanceledException || cancellationToken.IsCancellationRequested
                || result.Exception.Message.Contains("cancel", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            throw result.Exception;
        }
    }

    /// <summary>Lets the user pick a backup file; returns its contents, or null when cancelled.</summary>
    public async Task<MemoryStream?> PickFileAsync()
    {
        var picked = await FilePicker.Default.PickAsync(new PickOptions { FileTypes = s_zipFiles }).ConfigureAwait(true);
        if (picked is null)
        {
            return null;
        }

        // A picked file (Android content stream) cannot always seek, which reading a zip needs.
        var copy = new MemoryStream();
        var source = await picked.OpenReadAsync().ConfigureAwait(false);
        await using (source.ConfigureAwait(false))
        {
            await source.CopyToAsync(copy).ConfigureAwait(false);
        }

        copy.Position = 0;
        return copy;
    }

    /// <summary>Reads a kept automatic backup into memory.</summary>
    public static async Task<MemoryStream> ReadFileAsync(string path)
    {
        var copy = new MemoryStream(await File.ReadAllBytesAsync(path).ConfigureAwait(false));
        return copy;
    }

    /// <summary>
    /// Merges a backup into the library. Before that the current library is copied too (an
    /// automatic copy), so even a restore can be undone.
    /// </summary>
    /// <exception cref="LibraryBackupException">Not a usable backup; nothing changed.</exception>
    public async Task<BackupRestoreResult> RestoreAsync(Stream backup)
    {
        // Checked first: a wrong file should not cost a safety copy (and push out an old one).
        backup.Position = 0;
        LibraryBackup.ReadManifest(backup);
        backup.Position = 0;

        var result = await Task.Run(async () =>
        {
            await Automatic.RunAsync().ConfigureAwait(false);
            return await LibraryBackup.RestoreAsync(_repository, backup).ConfigureAwait(false);
        }).ConfigureAwait(false);

        AutomaticBackupMade?.Invoke(this, EventArgs.Empty);
        if (result.ChangedAnything)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                WeakReferenceMessenger.Default.Send(new PlaylistsChangedMessage());
                WeakReferenceMessenger.Default.Send(new LibrarySyncedMessage());
            });

            // The restored data goes to the cloud (and the other devices) too.
            _sync.RequestSync();
        }

        return result;
    }
}
