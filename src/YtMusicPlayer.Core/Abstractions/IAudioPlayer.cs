using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>
/// Low-level audio output. Each platform provides its own implementation,
/// so the rest of the app never depends on a specific audio library.
/// </summary>
public interface IAudioPlayer
{
    /// <summary>Raised when <see cref="State"/> changes.</summary>
    event EventHandler<PlaybackState>? StateChanged;

    /// <summary>Raised when the current stream finishes playing.</summary>
    event EventHandler? PlaybackEnded;

    /// <summary>
    /// Raised when the operating system asks for the next track
    /// (media keys, Windows media flyout, Android notification, headset buttons).
    /// </summary>
    event EventHandler? NextRequested;

    /// <summary>Raised when the operating system asks for the previous track.</summary>
    event EventHandler? PreviousRequested;

    /// <summary>Current playback state.</summary>
    PlaybackState State { get; }

    /// <summary>
    /// Why playback last went to <see cref="PlaybackState.Failed"/>, as the platform player
    /// reported it (codec, network or HTTP error); null if it gave no reason.
    /// </summary>
    string? ErrorMessage { get; }

    /// <summary>Current position in the stream.</summary>
    TimeSpan Position { get; }

    /// <summary>Total length of the stream, if known.</summary>
    TimeSpan? Duration { get; }

    /// <summary>Volume from 0.0 (mute) to 1.0 (max).</summary>
    double Volume { get; set; }

    /// <summary>
    /// Starts playing <paramref name="stream"/> from the beginning.
    /// <paramref name="track"/> provides metadata for system media controls (title, artist, cover).
    /// </summary>
    Task PlayAsync(Track track, AudioStreamInfo stream, CancellationToken cancellationToken = default);

    /// <summary>Pauses playback.</summary>
    void Pause();

    /// <summary>Resumes paused playback.</summary>
    void Resume();

    /// <summary>Stops playback and releases the stream.</summary>
    void Stop();

    /// <summary>Moves to <paramref name="position"/> in the current stream.</summary>
    Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default);
}
