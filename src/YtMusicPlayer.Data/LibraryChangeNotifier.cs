using YtMusicPlayer.Core.Abstractions;

namespace YtMusicPlayer.Data;

/// <summary>
/// Raised by the repositories after the user changed likes or playlists (Observer pattern):
/// the sync service listens without the repositories knowing anything about sync.
/// </summary>
public sealed class LibraryChangeNotifier : ILibraryChangeNotifier
{
    public event EventHandler? Changed;

    internal void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
