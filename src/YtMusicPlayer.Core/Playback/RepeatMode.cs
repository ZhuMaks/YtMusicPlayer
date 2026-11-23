namespace YtMusicPlayer.Core.Playback;

/// <summary>What happens when a track or the whole queue ends.</summary>
public enum RepeatMode
{
    /// <summary>Stop after the last track.</summary>
    Off,

    /// <summary>Start the queue again after the last track.</summary>
    All,

    /// <summary>Replay the current track when it ends.</summary>
    One,
}
