using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>
/// Low-level audio output. Each platform (Windows, Android) provides its own implementation,
/// so the rest of the app never depends on a specific audio library.
/// </summary>
public interface IAudioPlayer
{
    /// <summary>Raised when <see cref="State"/> changes.</summary>
    event EventHandler<PlaybackState>? StateChanged;

    /// <summary>Raised when the current stream finishes playing.</summary>
    event EventHandler? PlaybackEnded;

    /// <summary>Current playback state.</summary>
    PlaybackState State { get; }

    /// <summary>Current position in the stream.</summary>
    TimeSpan Position { get; }

    /// <summary>Total length of the stream, if known.</summary>
    TimeSpan? Duration { get; }

    /// <summary>Volume from 0.0 (mute) to 1.0 (max).</summary>
    double Volume { get; set; }

    /// <summary>Starts playing <paramref name="stream"/> from the beginning.</summary>
    Task PlayAsync(AudioStreamInfo stream, CancellationToken cancellationToken = default);

    /// <summary>Pauses playback.</summary>
    void Pause();

    /// <summary>Resumes paused playback.</summary>
    void Resume();

    /// <summary>Stops playback and releases the stream.</summary>
    void Stop();

    /// <summary>Moves to <paramref name="position"/> in the current stream.</summary>
    void Seek(TimeSpan position);
}
