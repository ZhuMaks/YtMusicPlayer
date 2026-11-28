using System.Diagnostics.CodeAnalysis;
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

    // Resolving a stream takes 1-2 s, so resolved streams are cached (repeat, previous)
    // and the next track is prefetched while the current one plays.
    private const int MaxCachedStreams = 20;
    private static readonly TimeSpan s_expirySafetyMargin = TimeSpan.FromMinutes(5);
    private readonly Dictionary<string, AudioStreamInfo> _streamCache = [];

    // Links being looked up right now, one lookup per track (see ResolveSharedAsync). Shared with
    // the prefetch, which may finish on another thread, hence the lock around both dictionaries.
    private readonly Dictionary<string, Task<AudioStreamInfo>> _resolving = [];
    private readonly Lock _streamLock = new();

    // A queue change (autoplay added tracks, "Play next", shuffle) prefetches the new next track
    // after this pause, so it does not compete with a track that is just starting.
    private static readonly TimeSpan s_queueChangePrefetchDelay = TimeSpan.FromSeconds(2);

    // Pause before the second attempt to play a track (network hiccups usually pass by then).
    private readonly TimeSpan _retryDelay;

    // Id of the track already recovered once after a failure in the middle of playback.
    private string? _recoveredTrackId;

    // Unplayable tracks reached automatically (previous track ended, "Next") are skipped, as in
    // Spotify, but not endlessly: after this many failures in a row the player stops, because then
    // the problem is the network or YouTube itself. A track the user picked is never skipped.
    private const int MaxConsecutiveSkips = 3;
    private int _consecutiveFailures;
    private double _volume;
    private double _gain = 1;
    private double _fade = 1;

    /// <param name="queue">The play queue.</param>
    /// <param name="resolver">Finds the audio stream of a track.</param>
    /// <param name="player">Platform audio output.</param>
    /// <param name="retryDelay">Pause before retrying a failed track (tests pass zero).</param>
    public PlayerService(PlaybackQueue queue, IAudioStreamResolver resolver, IAudioPlayer player, TimeSpan? retryDelay = null)
    {
        _queue = queue;
        _resolver = resolver;
        _player = player;
        _retryDelay = retryDelay ?? TimeSpan.FromSeconds(1);
        _volume = player.Volume;

        _player.StateChanged += OnPlayerStateChanged;
        _player.PlaybackEnded += OnPlaybackEnded;
        _player.NextRequested += OnNextRequested;
        _player.PreviousRequested += OnPreviousRequested;
        _queue.Changed += OnQueueChanged;
    }

    /// <summary>Raised when <see cref="State"/> changes.</summary>
    public event EventHandler<PlaybackState>? StateChanged;

    /// <summary>Raised when a track cannot be resolved or played.</summary>
    public event EventHandler<PlaybackErrorEventArgs>? PlaybackFailed;

    /// <summary>Raised when playback stopped because <see cref="StopAfterCurrentTrack"/> was set.</summary>
    public event EventHandler? StoppedAfterTrack;

    /// <summary>
    /// Stop when the current track ends instead of playing the next one (sleep timer). The queue still
    /// moves on, so Play continues with the next track. Cleared once it has stopped.
    /// </summary>
    public bool StopAfterCurrentTrack { get; set; }

    /// <summary>The play queue (shuffle, repeat, current track).</summary>
    public PlaybackQueue Queue => _queue;

    /// <summary>Current state, including <see cref="PlaybackState.Loading"/> while a stream is resolved.</summary>
    public PlaybackState State => _isLoading ? PlaybackState.Loading : _player.State;

    /// <summary>Current position in the track.</summary>
    public TimeSpan Position => _player.Position;

    /// <summary>Length of the current track, if known.</summary>
    public TimeSpan? Duration => _player.Duration;

    /// <summary>The user's volume, from 0.0 to 1.0 (the slider).</summary>
    public double Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 1);
            ApplyVolume();
        }
    }

    /// <summary>
    /// An extra factor from 0.0 to 1.0 on top of <see cref="Volume"/>, set by the app itself
    /// (loudness levelling). Kept apart, so the user's own volume is never overwritten.
    /// </summary>
    public double Gain
    {
        get => _gain;
        set
        {
            _gain = Math.Clamp(value, 0, 1);
            ApplyVolume();
        }
    }

    /// <summary>
    /// A second app factor from 0.0 to 1.0 for smooth fades (start and end of a track, the sleep
    /// timer). Separate from <see cref="Gain"/>, so a fade never undoes the levelling.
    /// </summary>
    public double Fade
    {
        get => _fade;
        set
        {
            _fade = Math.Clamp(value, 0, 1);
            ApplyVolume();
        }
    }

    private void ApplyVolume() => _player.Volume = _volume * _gain * _fade;

    /// <summary>Replaces the queue with <paramref name="tracks"/> and starts playing.</summary>
    public Task PlayAsync(IEnumerable<Track> tracks, int startIndex = 0)
    {
        _queue.Load(tracks, startIndex);
        return PlayCurrentAsync();
    }

    /// <summary>
    /// Replaces the queue and plays the first track from <paramref name="position"/>
    /// (continue where another device stopped).
    /// </summary>
    public Task ResumeAsync(IEnumerable<Track> tracks, TimeSpan position)
    {
        _queue.Load(tracks);
        _recoveredTrackId = null;
        return PlayCurrentAsync(position > TimeSpan.Zero ? position : null);
    }

    /// <summary>Pauses if playing (e.g. when the sleep timer goes off).</summary>
    public void Pause()
    {
        if (State == PlaybackState.Playing)
        {
            _player.Pause();
        }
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

        return PlayCurrentAsync(skipOnFailure: true);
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

    /// <summary>
    /// Moves the playback position by <paramref name="delta"/> (negative = back), staying inside
    /// the track. Used by the arrow keys.
    /// </summary>
    public Task SeekByAsync(TimeSpan delta)
    {
        if (_queue.Current is not { } track)
        {
            return Task.CompletedTask;
        }

        var duration = _player.Duration ?? track.Duration;
        var target = _player.Position + delta;
        if (target < TimeSpan.Zero)
        {
            target = TimeSpan.Zero;
        }
        else if (duration > TimeSpan.Zero && target > duration)
        {
            target = duration;
        }

        return _player.SeekAsync(target);
    }

    /// <summary>Plays a track from the "Up next" list (index into <see cref="PlaybackQueue.Upcoming"/>).</summary>
    public Task JumpToUpcomingAsync(int upcomingIndex)
    {
        _queue.JumpToUpcoming(upcomingIndex);
        return PlayCurrentAsync();
    }

    /// <summary>Plays a track of the queue that already played again (index into <see cref="PlaybackQueue.History"/>).</summary>
    public Task JumpToHistoryAsync(int historyIndex)
    {
        _queue.JumpToHistory(historyIndex);
        return PlayCurrentAsync();
    }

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
        _player.NextRequested -= OnNextRequested;
        _player.PreviousRequested -= OnPreviousRequested;
        _queue.Changed -= OnQueueChanged;

        // Cancelled, not disposed: a load still running may call Cancel on it (see PlayCurrentAsync).
        _loadCts?.Cancel();
    }

    /// <param name="resumeAt">Position to continue from (after recovering a failed stream).</param>
    /// <param name="skipOnFailure">Move on to the next track if this one can't be played
    /// (true only when the track was reached automatically, not picked by the user).</param>
    private async Task PlayCurrentAsync(TimeSpan? resumeAt = null, bool skipOnFailure = false)
    {
        var track = _queue.Current;
        if (track is null)
        {
            return;
        }

        if (resumeAt is null)
        {
            // A new track gets its own chance to recover from a failure.
            _recoveredTrackId = null;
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
            await PlayWithRetryAsync(track, token);

            if (resumeAt is { } position)
            {
                await _player.SeekAsync(position, token);
            }

            _consecutiveFailures = 0;

            // Fire-and-forget: errors are swallowed inside, the next track just loads normally.
            _ = PrefetchAsync(_queue.PeekNext());
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The user switched to another track: nothing to report.
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _consecutiveFailures++;
            var skip = skipOnFailure
                && _consecutiveFailures < MaxConsecutiveSkips
                && _queue.PeekNext() is { } next
                && next.Id != track.Id;
            PlaybackFailed?.Invoke(this, new PlaybackErrorEventArgs(track, ex, skip));

            if (skip && !token.IsCancellationRequested)
            {
                SetLoading(false);
                _queue.MoveNext(userInitiated: true);
                await PlayCurrentAsync(skipOnFailure: true);
                return;
            }
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                SetLoading(false);
            }
        }
    }

    // Stream links expire after a few hours and networks drop: one more try with a fresh link
    // fixes most failures, so the user does not have to press play again.
    private async Task PlayWithRetryAsync(Track track, CancellationToken token)
    {
        try
        {
            await ResolveAndPlayAsync(track, token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ForgetStream(track.Id);
            await Task.Delay(_retryDelay, token);
            await ResolveAndPlayAsync(track, token);
        }
    }

    private async Task ResolveAndPlayAsync(Track track, CancellationToken token)
    {
        var stream = await GetStreamAsync(track, token);
        token.ThrowIfCancellationRequested();
        await _player.PlayAsync(track, stream, token);
    }

    private async Task<AudioStreamInfo> GetStreamAsync(Track track, CancellationToken token)
    {
        if (TryGetCachedStream(track.Id, out var cached))
        {
            return cached;
        }

        // Switching away stops the waiting, not the lookup itself (see ResolveSharedAsync).
        return await ResolveSharedAsync(track.Id).WaitAsync(token);
    }

    /// <summary>Looks a track's link up once, however many callers ask for it meanwhile.</summary>
    /// <remarks>
    /// The lookup belongs to no caller and is never cancelled, so:
    /// - pressing "Next" while that track's prefetch is still running waits for it (often a moment
    ///   away) instead of starting over and taking the full 1-2 s again;
    /// - skipping quickly through tracks does not throw almost-finished links away: they land in
    ///   the cache, and going back to such a track starts at once.
    /// </remarks>
    private Task<AudioStreamInfo> ResolveSharedAsync(string trackId)
    {
        lock (_streamLock)
        {
            if (_resolving.TryGetValue(trackId, out var running))
            {
                return running;
            }

            var lookup = ResolveAndCacheAsync(trackId);

            // A lookup that finished at once (a cached or fake resolver) has already cleaned up.
            if (!lookup.IsCompleted)
            {
                _resolving[trackId] = lookup;
            }

            return lookup;
        }
    }

    private async Task<AudioStreamInfo> ResolveAndCacheAsync(string trackId)
    {
        try
        {
            var stream = await _resolver.ResolveAsync(trackId).ConfigureAwait(false);
            CacheStream(trackId, stream);
            return stream;
        }
        finally
        {
            // Success or failure, the next request starts a fresh lookup (a failed one is retried).
            lock (_streamLock)
            {
                _resolving.Remove(trackId);
            }
        }
    }

    private async Task PrefetchAsync(Track? track)
    {
        if (track is null || TryGetCachedStream(track.Id, out _))
        {
            return;
        }

        try
        {
            await ResolveSharedAsync(track.Id).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Prefetch is an optimisation only; a failure is handled when the track actually plays.
        }
    }

    // The next track can change long after the current one started: autoplay appends a radio,
    // the user picks "Play next" or shuffles. Without this such a track was looked up only when
    // it was switched to - the 1-2 s pause before it started.
    private async void OnQueueChanged(object? sender, EventArgs e)
    {
        if (_queue.Current is null)
        {
            return;
        }

        try
        {
            await Task.Delay(s_queueChangePrefetchDelay);
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        if (!_isLoading && _queue.Current is { } current && _queue.PeekNext() is { } next && next.Id != current.Id)
        {
            await PrefetchAsync(next);
        }
    }

    private bool TryGetCachedStream(string trackId, [NotNullWhen(true)] out AudioStreamInfo? stream)
    {
        lock (_streamLock)
        {
            if (_streamCache.TryGetValue(trackId, out var cached)
                && (cached.ExpiresAt is null || cached.ExpiresAt > DateTimeOffset.UtcNow + s_expirySafetyMargin))
            {
                stream = cached;
                return true;
            }

            _streamCache.Remove(trackId);
            stream = null;
            return false;
        }
    }

    private void ForgetStream(string trackId)
    {
        lock (_streamLock)
        {
            _streamCache.Remove(trackId);
        }
    }

    private void CacheStream(string trackId, AudioStreamInfo stream)
    {
        lock (_streamLock)
        {
            if (_streamCache.Count >= MaxCachedStreams)
            {
                // Dictionary keeps insertion order in practice, but that is not guaranteed:
                // removing any entry is good enough for a small cache.
                _streamCache.Remove(_streamCache.Keys.First());
            }

            _streamCache[trackId] = stream;
        }
    }

    private void OnPlaybackEnded(object? sender, EventArgs e)
    {
        if (StopAfterCurrentTrack)
        {
            StopAfterCurrentTrack = false;
            _queue.MoveNext(userInitiated: false);
            Stop();
            StoppedAfterTrack?.Invoke(this, EventArgs.Empty);
            return;
        }

        // Auto-continue: the queue decides what comes next (next track, repeat, or the end).
        if (_queue.MoveNext(userInitiated: false) is null)
        {
            Stop();
            return;
        }

        _ = PlayCurrentAsync(skipOnFailure: true);
    }

    // System media controls behave exactly like the app's own buttons.
    private void OnNextRequested(object? sender, EventArgs e) => _ = NextAsync();

    private void OnPreviousRequested(object? sender, EventArgs e) => _ = PreviousAsync();

    private void OnPlayerStateChanged(object? sender, PlaybackState state)
    {
        if (_isLoading)
        {
            return;
        }

        // The audio broke in the middle of a track (typically an expired link after a long pause):
        // get a fresh link once and continue from the same position.
        if (state == PlaybackState.Failed && _queue.Current is { } track && _recoveredTrackId != track.Id)
        {
            _recoveredTrackId = track.Id;
            var position = _player.Position;
            ForgetStream(track.Id);
            _ = PlayCurrentAsync(position);
            return;
        }

        if (state == PlaybackState.Failed && _queue.Current is { } failedTrack)
        {
            var reason = _player.ErrorMessage ?? "The audio stream stopped working.";
            PlaybackFailed?.Invoke(this, new PlaybackErrorEventArgs(failedTrack, new InvalidOperationException(reason)));
        }

        StateChanged?.Invoke(this, state);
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
