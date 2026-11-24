using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Playback;

/// <summary>Describes a track that could not be played.</summary>
public sealed class PlaybackErrorEventArgs(Track track, Exception error) : EventArgs
{
    /// <summary>The track that failed.</summary>
    public Track Track { get; } = track;

    /// <summary>What went wrong.</summary>
    public Exception Error { get; } = error;
}
