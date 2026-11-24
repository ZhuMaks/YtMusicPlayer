using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Playback;

/// <summary>
/// "Autoplay" as on YouTube: the music never stops. When the queue is about to run out, tracks
/// similar to the current one are appended. Also starts a radio from any track on request.
/// </summary>
/// <remarks>
/// Continuations deliberately run without ConfigureAwait(false): they come back to the UI thread
/// (the caller's synchronization context), because <see cref="PlaybackQueue"/> is not thread-safe
/// and is also changed by the UI.
/// </remarks>
public sealed class AutoplayService : IDisposable
{
    /// <summary>Extend the queue when this many or fewer tracks are left after the current one (0 = on the last track).</summary>
    public const int RefillThreshold = 0;

    private const int RadioLength = 25;

    private readonly PlayerService _player;
    private readonly IRadioService _radio;

    // Seeds already used for extending, so the same radio is never requested twice in a row.
    private readonly HashSet<string> _usedSeeds = new(StringComparer.Ordinal);
    private bool _isExtending;

    public AutoplayService(PlayerService player, IRadioService radio)
    {
        _player = player;
        _radio = radio;
        _player.Queue.CurrentChanged += OnCurrentChanged;
    }

    /// <summary>Raised when a radio request fails (the message can be shown to the user).</summary>
    public event EventHandler<Exception>? RadioFailed;

    /// <summary>Whether the queue is extended automatically. A user setting.</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Plays <paramref name="seed"/> right away and fills the queue with similar tracks
    /// (YouTube Music's behaviour when you tap a song).
    /// </summary>
    public async Task StartRadioAsync(Track seed, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(seed);

        _usedSeeds.Clear();
        await _player.PlayAsync([seed]);
        await ExtendAsync(seed, cancellationToken);
    }

    public void Dispose() => _player.Queue.CurrentChanged -= OnCurrentChanged;

    private void OnCurrentChanged(object? sender, Track? track)
    {
        var queue = _player.Queue;
        if (!IsEnabled || track is null || queue.RepeatMode != RepeatMode.Off || queue.Upcoming.Count > RefillThreshold)
        {
            return;
        }

        _ = ExtendAsync(track, CancellationToken.None);
    }

    private async Task ExtendAsync(Track seed, CancellationToken cancellationToken)
    {
        if (_isExtending || !_usedSeeds.Add(seed.Id))
        {
            return;
        }

        _isExtending = true;
        try
        {
            var similar = await _radio.GetRadioAsync(seed, RadioLength, cancellationToken);
            _player.Queue.EnqueueRange(similar);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _usedSeeds.Remove(seed.Id);
            RadioFailed?.Invoke(this, ex);
        }
        finally
        {
            _isExtending = false;
        }
    }
}
