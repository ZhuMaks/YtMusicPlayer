using YtMusicPlayer.Core.Downloads;

namespace YtMusicPlayer.Services;

/// <summary>
/// Copies downloaded tracks to the device's public Music folder ("Music/YtMusicPlayer"), where
/// other players and the file manager see them. The app's own copies stay, for offline playback.
/// </summary>
/// <remarks>
/// Android 10+ adds files through MediaStore: no storage permission is needed, and the music
/// apps find them at once. Android 8-9 still writes the folder directly, which needs the
/// storage permission (asked once). Windows copies into the user's Music folder.
/// </remarks>
public static class MusicFolderExporter
{
    public const string FolderName = "YtMusicPlayer";

    // Characters no file system on Android or Windows accepts (Android itself reports only a few).
    private static readonly HashSet<char> s_invalidChars =
        [.. Path.GetInvalidFileNameChars(), '/', '\\', ':', '*', '?', '"', '<', '>', '|'];

    /// <summary>Where the files go, for the UI.</summary>
    public static string LocationText =>
#if WINDOWS
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), FolderName);
#else
        $"Music/{FolderName}";
#endif

    /// <summary>Copies the tracks not exported yet; returns how many were copied.</summary>
    public static async Task<int> ExportAsync(IReadOnlyList<DownloadedTrack> downloads, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(downloads);

#if ANDROID
        if (!OperatingSystem.IsAndroidVersionAtLeast(29)
            && await Permissions.RequestAsync<Permissions.StorageWrite>() != PermissionStatus.Granted)
        {
            throw new UnauthorizedAccessException("Storage permission was not granted.");
        }
#endif

        var copied = 0;
        foreach (var download in downloads)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!File.Exists(download.FilePath))
            {
                continue;
            }

            var name = FileName(download);
            if (await Task.Run(() => CopyIfMissing(download.FilePath, name, download), cancellationToken))
            {
                copied++;
            }
        }

        return copied;
    }

    // "Artist - Title.webm", without characters that file systems refuse.
    private static string FileName(DownloadedTrack download)
    {
        var baseName = $"{download.Track.Artist} - {download.Track.Title}";
        var safe = new string(baseName.Select(c => s_invalidChars.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        if (safe.Length > 120)
        {
            safe = safe[..120];
        }

        return safe + Path.GetExtension(download.FilePath);
    }

    private static string MimeType(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".webm" => "audio/webm",
        ".m4a" or ".mp4" => "audio/mp4",
        ".mp3" => "audio/mpeg",
        _ => "audio/*",
    };

    // True when copied, false when it was there already.
    private static bool CopyIfMissing(string source, string fileName, DownloadedTrack download)
    {
#if ANDROID
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            return CopyThroughMediaStore(source, fileName, download);
        }

        var legacyFolder = Path.Combine(
            Android.OS.Environment.GetExternalStoragePublicDirectory(Android.OS.Environment.DirectoryMusic)!.AbsolutePath,
            FolderName);
        var copied = CopyToFolder(source, legacyFolder, fileName);
        if (copied)
        {
            // Tell the music apps about the new file.
            Android.Media.MediaScannerConnection.ScanFile(Platform.AppContext, [Path.Combine(legacyFolder, fileName)], [MimeType(fileName)], null);
        }

        return copied;
#elif WINDOWS
        return CopyToFolder(source, LocationText, fileName);
#else
        return false;
#endif
    }

    private static bool CopyToFolder(string source, string folder, string fileName)
    {
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, fileName);
        if (File.Exists(target))
        {
            return false;
        }

        File.Copy(source, target);
        return true;
    }

#if ANDROID
    [System.Runtime.Versioning.SupportedOSPlatform("android29.0")]
    private static bool CopyThroughMediaStore(string source, string fileName, DownloadedTrack download)
    {
        var resolver = Platform.AppContext.ContentResolver!;
        var collection = Android.Provider.MediaStore.Audio.Media.GetContentUri(Android.Provider.MediaStore.VolumeExternalPrimary)!;
        var relativePath = $"{Android.OS.Environment.DirectoryMusic}/{FolderName}/";

        // Already exported (same name in our folder)?
        using (var existing = resolver.Query(
            collection,
            [Android.Provider.IBaseColumns.Id],
            $"{Android.Provider.MediaStore.IMediaColumns.DisplayName} = ? AND {Android.Provider.MediaStore.IMediaColumns.RelativePath} = ?",
            [fileName, relativePath],
            null))
        {
            if (existing?.Count > 0)
            {
                return false;
            }
        }

        var values = new Android.Content.ContentValues();
        values.Put(Android.Provider.MediaStore.IMediaColumns.DisplayName, fileName);
        values.Put(Android.Provider.MediaStore.IMediaColumns.MimeType, MimeType(fileName));
        values.Put(Android.Provider.MediaStore.IMediaColumns.RelativePath, relativePath);
        values.Put(Android.Provider.MediaStore.IMediaColumns.Title, download.Track.Title);
        values.Put(Android.Provider.MediaStore.Audio.IAudioColumns.Artist, download.Track.Artist);

        // Hidden from other apps until the copy is complete.
        values.Put(Android.Provider.MediaStore.IMediaColumns.IsPending, 1);

        var uri = resolver.Insert(collection, values) ?? throw new IOException("MediaStore refused the new file.");
        try
        {
            using (var output = resolver.OpenOutputStream(uri) ?? throw new IOException("Could not open the new file."))
            using (var input = File.OpenRead(source))
            {
                input.CopyTo(output);
            }

            values.Clear();
            values.Put(Android.Provider.MediaStore.IMediaColumns.IsPending, 0);
            resolver.Update(uri, values, null, null);
            return true;
        }
        catch
        {
            resolver.Delete(uri, null, null);
            throw;
        }
    }
#endif
}
