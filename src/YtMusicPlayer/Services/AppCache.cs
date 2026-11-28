namespace YtMusicPlayer.Services;

/// <summary>
/// The app's cache folder: covers and temporary files. Shown in Settings with its size, and
/// can be cleared there, so it never grows unnoticed.
/// </summary>
/// <remarks>
/// Not the downloads (the user's own files) and not the smart cache (it has its own limit): only
/// what the system calls the app's cache. On Android the covers are kept by Glide, the image
/// library MAUI uses; its files are removed through Glide itself, which also forgets the images it
/// still holds in memory - deleting them behind its back could leave it reading missing files.
/// </remarks>
public static class AppCache
{
    /// <summary>Bytes in the cache folder (counted on a worker thread).</summary>
    public static Task<long> GetSizeAsync() => Task.Run(() => SizeOf(new DirectoryInfo(FileSystem.CacheDirectory)));

    /// <summary>Empties the cache; files in use at the moment are skipped.</summary>
    public static async Task ClearAsync()
    {
#if ANDROID
        var context = Android.App.Application.Context;
        await MainThread.InvokeOnMainThreadAsync(() => Bumptech.Glide.Glide.Get(context).ClearMemory());
        await Task.Run(() => Bumptech.Glide.Glide.Get(context).ClearDiskCache());
#endif
        await Task.Run(() => DeleteContents(new DirectoryInfo(FileSystem.CacheDirectory)));
    }

    private static long SizeOf(DirectoryInfo folder)
    {
        if (!folder.Exists)
        {
            return 0;
        }

        long total = 0;
        foreach (var file in folder.EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
        {
            total += file.Length;
        }

        return total;
    }

    private static void DeleteContents(DirectoryInfo folder)
    {
        if (!folder.Exists)
        {
            return;
        }

        foreach (var file in folder.EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
        {
            try
            {
                file.Delete();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // In use right now (a cover being written, a track being exported): it stays.
            }
        }
    }
}
