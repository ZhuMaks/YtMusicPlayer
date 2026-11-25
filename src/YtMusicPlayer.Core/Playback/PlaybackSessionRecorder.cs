using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Playback;

/// <summary>
/// Saves what this device is playing, so another device can continue from here.
/// </summary>
/// <remarks>
/// Saved when a track starts and when playback is paused (with the position), and on request
/// (the app asks when it goes to the background). Not every second: each save also starts a sync.
/// </remarks>
public sealed class PlaybackSessionRecorder : IDisposable
{
    /// <summary>How much of the queue is kept: enough to continue listening, small enough to sync.</summary>
    internal const int MaxTracks = 100;

    private readonly PlayerService _player;
    private readonly IPlaybackSessionRepository _sessions;
    private readonly IDeviceIdentity _device;
    private readonly TimeProvider _time;

    // Saves come from player events on any thread; one at a time keeps the stored session the latest.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _started;

    public PlaybackSessionRecorder(PlayerService player, IPlaybackSessionRepository sessions, IDeviceIdentity device, TimeProvider time)
    {
        _player = player;
        _sessions = sessions;
        _device = device;
        _time = time;
    }

    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _player.Queue.CurrentChanged += OnCurrentChanged;
        _player.StateChanged += OnStateChanged;
    }

    /// <summary>Saves the current track, queue and position now.</summary>
    public Task SaveAsync(CancellationToken cancellationToken = default) => SaveAsync(_player.Position, cancellationToken);

    public void Dispose()
    {
        if (_started)
        {
            _player.Queue.CurrentChanged -= OnCurrentChanged;
            _player.StateChanged -= OnStateChanged;
        }

        _gate.Dispose();
    }

    private async Task SaveAsync(TimeSpan position, CancellationToken cancellationToken)
    {
        if (_player.Queue.Current is not { } current)
        {
            return;
        }

        var tracks = new[] { current }.Concat(_player.Queue.Upcoming).Take(MaxTracks).ToList();
        var session = new PlaybackSession(_device.Id, _device.Name, tracks, position, _time.GetUtcNow());

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _sessions.SaveAsync(session, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    // A new track starts at 0:00 (the player may still report the old track's position at this moment).
    private void OnCurrentChanged(object? sender, Track? track)
    {
        if (track is not null)
        {
            SaveInBackground(TimeSpan.Zero);
        }
    }

    private void OnStateChanged(object? sender, PlaybackState state)
    {
        if (state == PlaybackState.Paused)
        {
            SaveInBackground(_player.Position);
        }
    }

    private void SaveInBackground(TimeSpan position) => _ = SaveSafelyAsync(position);

    private async Task SaveSafelyAsync(TimeSpan position)
    {
        try
        {
            await SaveAsync(position, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Continuing on another device is a convenience; playback must never fail because of it.
            System.Diagnostics.Debug.WriteLine($"[Session] Saving failed: {ex}");
        }
    }
}
