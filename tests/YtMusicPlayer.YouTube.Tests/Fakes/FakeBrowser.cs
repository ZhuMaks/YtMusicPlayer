using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.YouTube.Tests.Fakes;

internal sealed class FakeBrowser : IExternalBrowser
{
    public Uri? OpenedUri { get; private set; }

    public Task OpenAsync(Uri uri, CancellationToken cancellationToken = default)
    {
        OpenedUri = uri;
        return Task.CompletedTask;
    }
}
