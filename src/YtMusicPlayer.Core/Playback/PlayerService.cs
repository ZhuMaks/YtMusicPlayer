using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Playback;

/// <summary>
/// The "brain" of the player: connects the queue (what to play), the stream resolver
/// (where to get audio) and the audio player (how to play it).
/// </summary>
/// <remarks>
/// This is a Facade over three collaborators. ViewModels talk only to this class,
/// and because it depends on interfaces it is fully unit-testable with fakes.
/// </remarks>
public sealed class PlayerService : IDisposable
{
    // "Previous" restarts the current track if it has played longer than this (as in Spotify).
    private static readonly TimeSpan s_restartThreshold = TimeSpan.FromSeconds(3);

    private readonly PlaybackQueue _queue;
    private readonly IAudioStreamResolver _resolver;
    private readonly IAudioPlayer _player;

    // Cancels resolving of a track when the user quickly switches to another one.
    private CancellationTokenSource? _loadCts;
    private bool _isLoading;

    // Stream of the last played track, reused for "repeat one" while the URL is valid.
    private (string TrackId, AudioStreamInfo Stream)? _lastStream;

    public PlayerService(PlaybackQueue queue, IAudioStreamResolver resolver, IAudioPlayer player)
    {
        _queue = queue;
        _resolver = resolver;
        _player = player;

        _player.StateChanged += OnPlayerStateChanged;
        _player.PlaybackEnded += OnPlaybackEnded;
    }

    /// <summary>Raised when <see cref="State"/> changes.</summary>
    public event EventHandler<PlaybackState>? StateChanged;

    /// <summary>Raised when a track cannot be resolved or played.</summary>
    public event EventHandler<PlaybackErrorEventArgs>? PlaybackFailed;

    /// <summary>The play queue (shuffle, repeat, current track).</summary>
    public PlaybackQueue Queue => _queue;

    /// <summary>Current state, including <see cref="PlaybackState.Loading"/> while a stream is resolved.</summary>
    public PlaybackState State => _isLoading ? PlaybackState.Loading : _player.State;

    /// <summary>Current position in the track.</summary>
    public TimeSpan Position => _player.Position;

    /// <summary>Length of the current track, if known.</summary>
    public TimeSpan? Duration => _player.Duration;

    /// <summary>Volume from 0.0 to 1.0.</summary>
    public double Volume
    {
        get => _player.Volume;
        set => _player.Volume = Math.Clamp(value, 0, 1);
    }

    /// <summary>Replaces the queue with <paramref name="tracks"/> and starts playing.</summary>
    public Task PlayAsync(IEnumerable<Track> tracks, int startIndex = 0)
    {
        _queue.Load(tracks, startIndex);
        return PlayCurrentAsync();
    }

    /// <summary>Pauses, resumes or restarts playback depending on the current state.</summary>
    public Task TogglePlayPauseAsync()
    {
        switch (State)
        {
            case PlaybackState.Playing:
                _player.Pause();
                break;
            case PlaybackState.Paused:
                _player.Resume();
                break;
            case PlaybackState.Stopped or PlaybackState.Failed:
                return PlayCurrentAsync();
        }

        return Task.CompletedTask;
    }

    /// <summary>Skips to the next track (wraps around only when repeat is on).</summary>
    public Task NextAsync()
    {
        if (_queue.MoveNext(userInitiated: true) is null)
        {
            Stop();
            return Task.CompletedTask;
        }

        return PlayCurrentAsync();
    }

    /// <summary>Restarts the track, or goes to the previous one if the track has just started.</summary>
    public Task PreviousAsync()
    {
        if (_player.Position > s_restartThreshold)
        {
            return _player.SeekAsync(TimeSpan.Zero);
        }

        var before = _queue.Current;
        _queue.MovePrevious();

        return ReferenceEquals(before, _queue.Current)
            ? _player.SeekAsync(TimeSpan.Zero)
            : PlayCurrentAsync();
    }

    /// <summary>Moves to <paramref name="position"/> in the current track.</summary>
    public Task SeekAsync(TimeSpan position) => _player.SeekAsync(position);

    /// <summary>Stops playback.</summary>
    public void Stop()
    {
        _loadCts?.Cancel();
        SetLoading(false);
        _player.Stop();
    }

    public void Dispose()
    {
        _player.StateChanged -= OnPlayerStateChanged;
        _player.PlaybackEnded -= OnPlaybackEnded;
        _loadCts?.Cancel();
        _loadCts?.Dispose();
    }

    private async Task PlayCurrentAsync()
    {
        var track = _queue.Current;
        if (track is null)
        {
            return;
        }

        // Cancel a previous, still-loading track. The old source is not disposed here on purpose:
        // its token may still be in use by the awaiting call, and an undisposed CTS without
        // timers holds no unmanaged resources.
        _loadCts?.Cancel();
        _loadCts = new CancellationTokenSource();
        var token = _loadCts.Token;

        SetLoading(true);
        try
        {
            var stream = await GetStreamAsync(track, token);
            token.ThrowIfCancellationRequested();

            await _player.PlayAsync(track, stream, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The user switched to another track: nothing to report.
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            PlaybackFailed?.Invoke(this, new PlaybackErrorEventArgs(track, ex));
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                SetLoading(false);
            }
        }
    }

    private async Task<AudioStreamInfo> GetStreamAsync(Track track, CancellationToken token)
    {
        if (_lastStream is { } last
            && last.TrackId == track.Id
            && (last.Stream.ExpiresAt is null || last.Stream.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(5)))
        {
            return last.Stream;
        }

        var stream = await _resolver.ResolveAsync(track.Id, token);
        _lastStream = (track.Id, stream);
        return stream;
    }

    private void OnPlaybackEnded(object? sender, EventArgs e)
    {
        // Auto-continue: the queue decides what comes next (next track, repeat, or the end).
        if (_queue.MoveNext(userInitiated: false) is null)
        {
            Stop();
            return;
        }

        _ = PlayCurrentAsync();
    }

    private void OnPlayerStateChanged(object? sender, PlaybackState state)
    {
        if (!_isLoading)
        {
            StateChanged?.Invoke(this, state);
        }
    }

    private void SetLoading(bool isLoading)
    {
        if (_isLoading == isLoading)
        {
            return;
        }

        _isLoading = isLoading;
        StateChanged?.Invoke(this, State);
    }
}
