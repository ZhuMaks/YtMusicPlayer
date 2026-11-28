using Microsoft.Extensions.Time.Testing;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Playback;
using YtMusicPlayer.Core.Tests.Fakes;

namespace YtMusicPlayer.Core.Tests.Playback;

public sealed class FadeControllerTests : IDisposable
{
    private static readonly Track[] s_tracks = [new("a", "A", "X", TimeSpan.FromMinutes(3))];

    private readonly FakeTimeProvider _time = new();
    private readonly FakeAudioPlayer _audio = new();
    private readonly PlayerService _player;
    private readonly SleepTimer _sleep;
    private readonly FadeController _fades;

    public FadeControllerTests()
    {
        _player = new PlayerService(new PlaybackQueue(new Random(1)), new FakeStreamResolver(), _audio, retryDelay: TimeSpan.Zero);
        _sleep = new SleepTimer(_player, _time);
        _fades = new FadeController(_player, _sleep, _time);
    }

    public void Dispose()
    {
        _fades.Dispose();
        _sleep.Dispose();
        _player.Dispose();
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData(60.0, 1)]
    [InlineData(15.0, 0.5)]
    [InlineData(0.0, 0)]
    public void TheSleepTimer_FadesItsLastSeconds(double? secondsLeft, double expected) =>
        Assert.Equal(expected, FadeController.SleepTimerFade(secondsLeft is { } s ? TimeSpan.FromSeconds(s) : null), precision: 3);

    [Fact]
    public async Task TracksPlayAtTheUsersVolume_FromStartToEnd()
    {
        _player.Volume = 0.8;
        await _player.PlayAsync(s_tracks);

        foreach (var seconds in new[] { 0, 1, 60, 178, 180 })
        {
            _audio.Position = TimeSpan.FromSeconds(seconds);
            _fades.Tick();
            Assert.Equal(0.8, _audio.Volume, precision: 3);
        }
    }

    [Fact]
    public async Task TheSleepTimer_LowersTheVolume_OnTopOfTheUsersVolume()
    {
        _player.Volume = 0.8;
        await _player.PlayAsync(s_tracks);

        _sleep.Start(TimeSpan.FromSeconds(15));
        _fades.Tick();

        Assert.Equal(0.4, _audio.Volume, precision: 3);
        Assert.Equal(0.8, _player.Volume, precision: 3); // the user's own volume is untouched
    }
}
