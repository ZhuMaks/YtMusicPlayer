namespace YtMusicPlayer.Core.Abstractions;

/// <summary>Whether downloads may run now (e.g. "only on Wi-Fi"); the app decides.</summary>
public interface IDownloadConditions
{
    bool CanDownloadNow { get; }

    /// <summary>Raised when <see cref="CanDownloadNow"/> may have changed.</summary>
    event EventHandler? Changed;
}
