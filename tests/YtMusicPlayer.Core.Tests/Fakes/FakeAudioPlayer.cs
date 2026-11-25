using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Tests.Fakes;

/// <summary>In-memory player: records what it was asked to play, no real audio.</summary>
internal sealed class FakeAudioPlayer : IAudioPlayer
{
    public event EventHandler<PlaybackState>? StateChanged;

    public event EventHandler? PlaybackEnded;

    public event EventHandler? NextRequested;

    public event EventHandler? PreviousRequested;

    public List<Track> PlayedTracks { get; } = [];

    public PlaybackState State { get; private set; } = PlaybackState.Stopped;

    public string? ErrorMessage { get; set; }

    public TimeSpan Position { get; set; }

    public TimeSpan? Duration => PlayedTracks.LastOrDefault()?.Duration;

    public double Volume { get; set; } = 1;

    /// <summary>How many next PlayAsync calls should fail (like a broken stream link).</summary>
    public int FailNextPlays { get; set; }

    public Task PlayAsync(Track track, AudioStreamInfo stream, CancellationToken cancellationToken = default)
    {
        if (FailNextPlays > 0)
        {
            FailNextPlays--;
            throw new InvalidOperationException("The stream could not be opened.");
        }

        PlayedTracks.Add(track);
        Position = TimeSpan.Zero;
        SetState(PlaybackState.Playing);
        return Task.CompletedTask;
    }

    public void Pause() => SetState(PlaybackState.Paused);

    public void Resume() => SetState(PlaybackState.Playing);

    public void Stop() => SetState(PlaybackState.Stopped);

    public Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default)
    {
        Position = position;
        return Task.CompletedTask;
    }

    /// <summary>Simulates the audio breaking in the middle of a track.</summary>
    public void FailPlayback() => SetState(PlaybackState.Failed);

    /// <summary>Simulates the current track playing to its end.</summary>
    public void FinishTrack() => PlaybackEnded?.Invoke(this, EventArgs.Empty);

    /// <summary>Simulates the "next" media key.</summary>
    public void PressSystemNext() => NextRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Simulates the "previous" media key.</summary>
    public void PressSystemPrevious() => PreviousRequested?.Invoke(this, EventArgs.Empty);

    private void SetState(PlaybackState state)
    {
        State = state;
        StateChanged?.Invoke(this, state);
    }
}
