using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Playback;

namespace YtMusicPlayer.Services;

/// <summary>
/// The two "make listening nicer" switches of Settings, kept on this device: volume levelling and
/// skipping non-music parts. Applies them at start-up and loads each new track's segments.
/// (The sleep timer's fade needs no switch: see FadeController.)
/// </summary>
public sealed class PlaybackEnhancements
{
    private const string LevelKey = "playback.level-volume";
    private const string SkipKey = "playback.skip-offtopic";

    private readonly LoudnessLeveler _leveler;
    private readonly OffTopicSkipper _skipper;

    public PlaybackEnhancements(PlayerService player, LoudnessLeveler leveler, OffTopicSkipper skipper, FadeController fades)
    {
        _leveler = leveler;
        _skipper = skipper;
        _ = fades; // created here so the sleep timer fades from the start
        _leveler.IsEnabled = Preferences.Default.Get(LevelKey, true);
        _skipper.IsEnabled = Preferences.Default.Get(SkipKey, true);
        player.Queue.CurrentChanged += OnCurrentChanged;
    }

    /// <summary>Turn loud tracks down to the same level (on by default, like YouTube).</summary>
    public bool LevelVolume
    {
        get => _leveler.IsEnabled;
        set
        {
            _leveler.IsEnabled = value;
            Preferences.Default.Set(LevelKey, value);
        }
    }

    /// <summary>Jump over talking, intros and credits in music videos.</summary>
    public bool SkipOffTopic
    {
        get => _skipper.IsEnabled;
        set
        {
            _skipper.IsEnabled = value;
            Preferences.Default.Set(SkipKey, value);
        }
    }

    private void OnCurrentChanged(object? sender, Track? track)
    {
        if (track is not null)
        {
            _ = _skipper.LoadAsync(track);
        }
    }
}
