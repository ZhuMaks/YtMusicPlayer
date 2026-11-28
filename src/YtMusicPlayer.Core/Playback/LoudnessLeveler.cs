using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Playback;

/// <summary>
/// "Normalize volume": a track louder than YouTube's reference level is turned down by the amount
/// YouTube publishes for it, so the next track does not suddenly blast out.
/// </summary>
/// <remarks>
/// It works through <see cref="PlayerService.Gain"/>, a factor on top of the user's own volume:
/// the slider and the system volume keep working as before, and turning levelling off restores
/// the original loudness. Quieter tracks are left as they are (as on YouTube): making them louder
/// would need more than full volume, which can only distort.
/// </remarks>
public sealed class LoudnessLeveler : IDisposable
{
    private static readonly TimeSpan s_prefetchDelay = TimeSpan.FromSeconds(8);

    private readonly PlayerService _player;
    private readonly ILoudnessService _loudness;
    private bool _isEnabled;

    public LoudnessLeveler(PlayerService player, ILoudnessService loudness)
    {
        _player = player;
        _loudness = loudness;
        _player.Queue.CurrentChanged += OnCurrentChanged;
    }

    /// <summary>On/off (a setting); switching applies at once to the current track.</summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value)
            {
                return;
            }

            _isEnabled = value;
            _ = ApplyAsync(_player.Queue.Current);
        }
    }

    /// <summary>The volume factor for a loudness: louder than the reference is turned down, the rest is kept.</summary>
    public static double GainFor(double? loudnessDb) =>
        loudnessDb is double db && db > 0 ? Math.Pow(10, -db / 20) : 1;

    public void Dispose() => _player.Queue.CurrentChanged -= OnCurrentChanged;

    private void OnCurrentChanged(object? sender, Track? track) => _ = ApplyAsync(track);

    /// <summary>Looks the track's loudness up and sets the gain (also used directly by tests).</summary>
    public async Task ApplyAsync(Track? track)
    {
        if (!_isEnabled || track is null)
        {
            _player.Gain = 1;
            return;
        }

        double? loudness;
        try
        {
            loudness = await _loudness.GetLoudnessDbAsync(track.Id).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            loudness = null;
        }

        // Another track may have started meanwhile, or levelling was switched off.
        if (_isEnabled && _player.Queue.Current?.Id == track.Id)
        {
            _player.Gain = GainFor(loudness);
            _ = PrefetchNextAsync(track);
        }
    }

    // The next track's loudness is looked up while this one plays (like its audio link), so the
    // switch needs no request: a few seconds later, when this track's own start is done.
    private async Task PrefetchNextAsync(Track current)
    {
        await Task.Delay(s_prefetchDelay).ConfigureAwait(false);
        if (!_isEnabled || _player.Queue.Current?.Id != current.Id || _player.Queue.PeekNext() is not { } next || next.Id == current.Id)
        {
            return;
        }

        try
        {
            await _loudness.GetLoudnessDbAsync(next.Id).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Only a head start: the track asks again when it plays.
        }
    }
}
