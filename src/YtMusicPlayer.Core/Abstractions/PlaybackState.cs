namespace YtMusicPlayer.Core.Abstractions;

/// <summary>State of the audio player.</summary>
public enum PlaybackState
{
    Stopped,
    Loading,
    Playing,
    Paused,
    Failed,
}
