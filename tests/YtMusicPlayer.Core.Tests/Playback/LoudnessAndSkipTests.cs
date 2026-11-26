using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Playback;
using YtMusicPlayer.Core.Tests.Fakes;

namespace YtMusicPlayer.Core.Tests.Playback;

public sealed class LoudnessAndSkipTests : IDisposable
{
    private static readonly Track[] s_tracks =
    [
        new("loud", "Loud", "A", TimeSpan.FromMinutes(3)),
        new("quiet", "Quiet", "B", TimeSpan.FromMinutes(3)),
    ];

    private readonly FakeAudioPlayer _audio = new();
    private readonly PlayerService _player;
    private readonly FakeLoudness _loudness = new();

    public LoudnessAndSkipTests()
    {
        _player = new PlayerService(new PlaybackQueue(new Random(1)), new FakeStreamResolver(), _audio, retryDelay: TimeSpan.Zero);
    }

    public void Dispose() => _player.Dispose();

    [Theory]
    [InlineData(null, 1)]
    [InlineData(-4.0, 1)]
    [InlineData(0.0, 1)]
    [InlineData(6.0, 0.501)]
    [InlineData(20.0, 0.1)]
    public void Gain_TurnsDownOnlyTracksLouderThanTheReference(double? loudnessDb, double expected) =>
        Assert.Equal(expected, LoudnessLeveler.GainFor(loudnessDb), precision: 3);

    [Fact]
    public void TheUsersVolumeAndTheGain_AreSeparate()
    {
        _player.Volume = 0.8;
        _player.Gain = 0.5;

        Assert.Equal(0.4, _audio.Volume, precision: 6);
        Assert.Equal(0.8, _player.Volume, precision: 6);

        _player.Volume = 1;
        Assert.Equal(0.5, _audio.Volume, precision: 6);
    }

    [Fact]
    public async Task Leveler_SetsTheGainOfEachTrack_AndOffRestoresIt()
    {
        _loudness.Values["loud"] = 6;
        _loudness.Values["quiet"] = -3;
        using var leveler = new LoudnessLeveler(_player, _loudness) { IsEnabled = true };

        await _player.PlayAsync(s_tracks, 0);
        await leveler.ApplyAsync(_player.Queue.Current);
        Assert.Equal(0.501, _player.Gain, precision: 3);

        await _player.PlayAsync(s_tracks, 1);
        await leveler.ApplyAsync(_player.Queue.Current);
        Assert.Equal(1, _player.Gain);

        await _player.PlayAsync(s_tracks, 0);
        await leveler.ApplyAsync(_player.Queue.Current);
        leveler.IsEnabled = false;
        await leveler.ApplyAsync(_player.Queue.Current);
        Assert.Equal(1, _player.Gain);
    }

    [Fact]
    public async Task Skipper_JumpsOverEachSegmentOnce()
    {
        var segments = new FakeSegments();
        segments.Values["loud"] = [new SkipSegment(TimeSpan.Zero, TimeSpan.FromSeconds(20)), new SkipSegment(TimeSpan.FromSeconds(150), TimeSpan.FromSeconds(180))];
        var skipper = new OffTopicSkipper(segments);

        await skipper.LoadAsync(s_tracks[0]);

        Assert.Equal(TimeSpan.FromSeconds(20), skipper.GetSkipTarget("loud", TimeSpan.FromSeconds(1)));
        Assert.Null(skipper.GetSkipTarget("loud", TimeSpan.FromSeconds(5))); // sought back: let it play
        Assert.Null(skipper.GetSkipTarget("loud", TimeSpan.FromSeconds(60)));
        Assert.Equal(TimeSpan.FromSeconds(180), skipper.GetSkipTarget("loud", TimeSpan.FromSeconds(151)));
        Assert.Null(skipper.GetSkipTarget("quiet", TimeSpan.FromSeconds(1))); // another track

        skipper.IsEnabled = false;
        await skipper.LoadAsync(s_tracks[0]);
        Assert.Null(skipper.GetSkipTarget("loud", TimeSpan.FromSeconds(1)));
    }

    private sealed class FakeLoudness : ILoudnessService
    {
        public Dictionary<string, double> Values { get; } = [];

        public Task<double?> GetLoudnessDbAsync(string trackId, CancellationToken cancellationToken = default) =>
            Task.FromResult<double?>(Values.TryGetValue(trackId, out var db) ? db : null);
    }

    private sealed class FakeSegments : ISkipSegmentService
    {
        public Dictionary<string, IReadOnlyList<SkipSegment>> Values { get; } = [];

        public Task<IReadOnlyList<SkipSegment>> GetSegmentsAsync(string trackId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Values.TryGetValue(trackId, out var found) ? found : (IReadOnlyList<SkipSegment>)[]);
    }
}
