using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Playback;

/// <summary>Describes a track that could not be played.</summary>
public sealed class PlaybackErrorEventArgs(Track track, Exception error, bool skippedToNext = false) : EventArgs
{
    /// <summary>The track that failed.</summary>
    public Track Track { get; } = track;

    /// <summary>What went wrong.</summary>
    public Exception Error { get; } = error;

    /// <summary>True when the player moved on to the next track by itself.</summary>
    public bool SkippedToNext { get; } = skippedToNext;
}
