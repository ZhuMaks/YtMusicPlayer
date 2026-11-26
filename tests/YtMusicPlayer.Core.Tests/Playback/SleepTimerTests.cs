using Microsoft.Extensions.Time.Testing;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Playback;
using YtMusicPlayer.Core.Tests.Fakes;

namespace YtMusicPlayer.Core.Tests.Playback;

public sealed class SleepTimerTests : IDisposable
{
    private static readonly Track[] s_tracks =
    [
        new("a", "Track A", "Artist", TimeSpan.FromMinutes(3)),
        new("b", "Track B", "Artist", TimeSpan.FromMinutes(3)),
    ];

    // A clock the test moves by hand: no real waiting.
    private readonly FakeTimeProvider _time = new();
    private readonly FakeAudioPlayer _audio = new();
    private readonly PlayerService _player;
    private readonly SleepTimer _timer;
    private int _changes;

    public SleepTimerTests()
    {
        _player = new PlayerService(new PlaybackQueue(new Random(1)), new FakeStreamResolver(), _audio, retryDelay: TimeSpan.Zero);
        _timer = new SleepTimer(_player, _time);
        _timer.Changed += (_, _) => _changes++;
    }

    public void Dispose()
    {
        _timer.Dispose();
        _player.Dispose();
    }

    [Fact]
    public async Task Start_PausesWhenTimeIsUp()
    {
        await _player.PlayAsync(s_tracks);
        _timer.Start(TimeSpan.FromMinutes(15));

        _time.Advance(TimeSpan.FromMinutes(14));
        Assert.Equal(PlaybackState.Playing, _player.State);
        Assert.Equal(TimeSpan.FromMinutes(1), _timer.Remaining);

        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(PlaybackState.Paused, _player.State);
        Assert.False(_timer.IsActive);
        Assert.Null(_timer.Remaining);
    }

    [Fact]
    public async Task Cancel_KeepsPlaying()
    {
        await _player.PlayAsync(s_tracks);
        _timer.Start(TimeSpan.FromMinutes(15));

        _timer.Cancel();
        _time.Advance(TimeSpan.FromHours(1));

        Assert.Equal(PlaybackState.Playing, _player.State);
        Assert.False(_timer.IsActive);
    }

    [Fact]
    public async Task Start_AgainReplacesTheOldTime()
    {
        await _player.PlayAsync(s_tracks);
        _timer.Start(TimeSpan.FromMinutes(5));
        _timer.Start(TimeSpan.FromMinutes(30));

        _time.Advance(TimeSpan.FromMinutes(10));

        Assert.Equal(PlaybackState.Playing, _player.State);
        Assert.Equal(TimeSpan.FromMinutes(20), _timer.Remaining);
    }

    [Fact]
    public async Task EndOfTrack_StopsInsteadOfPlayingNext_AndPlayContinuesWithNext()
    {
        await _player.PlayAsync(s_tracks);
        _timer.StartEndOfTrack();
        Assert.True(_timer.StopsAtEndOfTrack);

        _audio.FinishTrack();

        Assert.Single(_audio.PlayedTracks);
        Assert.Equal(PlaybackState.Stopped, _player.State);
        Assert.False(_timer.IsActive);
        Assert.Equal("b", _player.Queue.Current?.Id);
    }

    [Fact]
    public void Changes_AreAnnounced()
    {
        _timer.Start(TimeSpan.FromMinutes(1));
        _timer.StartEndOfTrack();
        _timer.Cancel();

        Assert.Equal(3, _changes);
    }
}
