using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.Services;

/// <summary>Opens URLs in the default browser through MAUI's cross-platform <see cref="Launcher"/>.</summary>
public sealed class LauncherExternalBrowser : IExternalBrowser
{
    public async Task OpenAsync(Uri uri, CancellationToken cancellationToken = default)
    {
        var opened = await MainThread.InvokeOnMainThreadAsync(() => Launcher.Default.OpenAsync(uri));
        if (!opened)
        {
            throw new InvalidOperationException("Could not open the web browser.");
        }
    }
}
