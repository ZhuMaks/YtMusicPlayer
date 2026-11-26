using YtMusicPlayer.Core.Downloads;
using YtMusicPlayer.Resources.Strings;

namespace YtMusicPlayer.Services;

/// <summary>
/// Where downloads are saved: the app's private folder (default), the public Music folder, or a
/// folder the user picks. The choice belongs to this device.
/// </summary>
/// <remarks>
/// Android lets an app write to the public Music and Download folders without any permission
/// (since Android 11; Android 10 uses the legacy storage flag, 8-9 ask for the storage
/// permission). Other folders may refuse writing, so every choice is tested with a small file
/// before it is used. Files in a public folder are announced to the media scanner, so other
/// players find them.
/// </remarks>
public static class DownloadLocations
{
    private const string FolderKey = "downloads.folder";

    /// <summary>The app's own folder: private, removed with the app.</summary>
    public static string AppFolder => Path.Combine(FileSystem.AppDataDirectory, "downloads");

    /// <summary>Music/YtMusicPlayer, visible to other apps.</summary>
    public static string MusicFolder =>
#if ANDROID
        Path.Combine(
            Android.OS.Environment.GetExternalStoragePublicDirectory(Android.OS.Environment.DirectoryMusic)!.AbsolutePath,
            MusicFolderExporter.FolderName);
#else
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), MusicFolderExporter.FolderName);
#endif

    /// <summary>The saved folder if it can still be written to, else the app's own folder.</summary>
    public static string SavedOrDefault()
    {
        var saved = Preferences.Default.Get(FolderKey, string.Empty);
        return saved.Length > 0 && CanWrite(saved) ? saved : AppFolder;
    }

    public static void Save(string folder) => Preferences.Default.Set(FolderKey, folder);

    public static bool IsPrivate(string folder) =>
        Path.GetFullPath(folder).StartsWith(Path.GetFullPath(FileSystem.AppDataDirectory), StringComparison.Ordinal);

    /// <summary>"In the app (private)" or the folder's path, for the UI.</summary>
    public static string Describe(string folder) => IsPrivate(folder) ? AppResources.Download_FolderPrivate : folder;

    /// <summary>Asks for what the folder needs (Android 8-9: the storage permission) and tests writing to it.</summary>
    public static async Task<bool> PrepareAsync(string folder)
    {
#if ANDROID
        if (!IsPrivate(folder)
            && !OperatingSystem.IsAndroidVersionAtLeast(29)
            && await Permissions.RequestAsync<Permissions.StorageWrite>() != PermissionStatus.Granted)
        {
            return false;
        }
#else
        await Task.CompletedTask;
#endif
        return CanWrite(folder);
    }

    /// <summary>Lets the system's media library know about new files in a public folder (Android).</summary>
    public static void AnnounceToMediaLibrary(DownloadManager downloads)
    {
#if ANDROID
        downloads.Changed += (_, e) =>
        {
            if (e.State != DownloadState.Downloaded || e.TrackId is null
                || downloads.GetLocalFile(e.TrackId) is not { } path || IsPrivate(path))
            {
                return;
            }

            Android.Media.MediaScannerConnection.ScanFile(Platform.AppContext, [path], null, null);
        };
#else
        ArgumentNullException.ThrowIfNull(downloads);
#endif
    }

    private static bool CanWrite(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, $".write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }
}
