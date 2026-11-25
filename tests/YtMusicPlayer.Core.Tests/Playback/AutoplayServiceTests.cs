using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Playback;
using YtMusicPlayer.Core.Tests.Fakes;

namespace YtMusicPlayer.Core.Tests.Playback;

public sealed class AutoplayServiceTests : IDisposable
{
    private static readonly Track s_seed = T("seed");

    private readonly FakeAudioPlayer _audio = new();
    private readonly FakeRadio _radio = new();
    private readonly PlayerService _player;
    private readonly AutoplayService _autoplay;

    public AutoplayServiceTests()
    {
        _player = new PlayerService(new PlaybackQueue(new Random(1)), new FakeStreamResolver(), _audio, retryDelay: TimeSpan.Zero);
        _autoplay = new AutoplayService(_player, _radio);
        _radio.Stations["seed"] = [T("r1"), T("r2"), T("r3")];
        _radio.Stations["last"] = [T("n1"), T("n2")];
    }

    public void Dispose()
    {
        _autoplay.Dispose();
        _player.Dispose();
    }

    [Fact]
    public async Task StartRadio_PlaysSeed_ThenQueuesSimilarTracks()
    {
        await _autoplay.StartRadioAsync(s_seed);

        Assert.Equal("seed", _player.Queue.Current?.Id);
        Assert.Equal(["r1", "r2", "r3"], _player.Queue.Upcoming.Select(t => t.Id));
        Assert.Equal(["seed"], _radio.Requests);
    }

    [Fact]
    public async Task LastTrackOfPlaylist_ExtendsQueueWithItsRadio()
    {
        await _player.PlayAsync([T("first"), T("last")]);
        Assert.Empty(_radio.Requests);

        await _player.NextAsync();

        Assert.Equal(["last"], _radio.Requests);
        Assert.Equal(["n1", "n2"], _player.Queue.Upcoming.Select(t => t.Id));
    }

    [Fact]
    public async Task Disabled_DoesNotExtend()
    {
        _autoplay.IsEnabled = false;

        await _player.PlayAsync([T("last")]);

        Assert.Empty(_radio.Requests);
        Assert.Empty(_player.Queue.Upcoming);
    }

    [Fact]
    public async Task RepeatAll_DoesNotExtend()
    {
        _player.Queue.RepeatMode = RepeatMode.All;

        await _player.PlayAsync([T("last")]);

        Assert.Empty(_radio.Requests);
    }

    [Fact]
    public async Task RadioFailure_IsReported_NotThrown()
    {
        _radio.FailingSeeds.Add("seed");
        Exception? reported = null;
        _autoplay.RadioFailed += (_, ex) => reported = ex;

        await _autoplay.StartRadioAsync(s_seed);

        Assert.IsType<HttpRequestException>(reported);
        Assert.Equal("seed", _player.Queue.Current?.Id);
    }

    private static Track T(string id) => new(id, id, "Artist", TimeSpan.FromMinutes(3));
}
