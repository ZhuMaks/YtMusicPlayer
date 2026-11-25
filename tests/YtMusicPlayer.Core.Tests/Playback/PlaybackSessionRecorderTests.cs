using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Playback;
using YtMusicPlayer.Core.Tests.Fakes;

namespace YtMusicPlayer.Core.Tests.Playback;

public sealed class PlaybackSessionRecorderTests : IDisposable
{
    private static readonly Track[] s_tracks =
    [
        new("a", "A", "X", TimeSpan.FromMinutes(3)),
        new("b", "B", "X", TimeSpan.FromMinutes(3)),
        new("c", "C", "X", TimeSpan.FromMinutes(3)),
    ];

    private readonly FakeAudioPlayer _audio = new();
    private readonly PlayerService _player;
    private readonly FakeSessions _sessions = new();
    private readonly PlaybackSessionRecorder _recorder;

    public PlaybackSessionRecorderTests()
    {
        _player = new PlayerService(new PlaybackQueue(new Random(1)), new FakeStreamResolver(), _audio, retryDelay: TimeSpan.Zero);
        _recorder = new PlaybackSessionRecorder(_player, _sessions, new FakeDevice(), new FixedTimeProvider(new DateTimeOffset(2026, 11, 26, 10, 0, 0, TimeSpan.Zero)));
        _recorder.Start();
    }

    public void Dispose()
    {
        _recorder.Dispose();
        _player.Dispose();
    }

    [Fact]
    public async Task TrackStart_SavesTheCurrentTrackAndTheQueueAfterIt_FromTheStart()
    {
        await _player.PlayAsync(s_tracks, startIndex: 1);

        var session = _sessions.Saved[^1];
        Assert.Equal("pc", session.DeviceId);
        Assert.Equal(["b", "c"], session.Tracks.Select(t => t.Id));
        Assert.Equal(TimeSpan.Zero, session.Position);
    }

    [Fact]
    public async Task Pause_SavesThePosition()
    {
        await _player.PlayAsync(s_tracks);
        _audio.Position = TimeSpan.FromSeconds(83);

        await _player.TogglePlayPauseAsync();

        Assert.Equal(TimeSpan.FromSeconds(83), _sessions.Saved[^1].Position);
    }

    [Fact]
    public async Task Resume_PlaysTheFirstTrackFromThePosition()
    {
        await _player.ResumeAsync([s_tracks[2], s_tracks[0]], TimeSpan.FromSeconds(135));

        Assert.Equal("c", _audio.PlayedTracks[^1].Id);
        Assert.Equal(TimeSpan.FromSeconds(135), _audio.Position);
        Assert.Equal(["a"], _player.Queue.Upcoming.Select(t => t.Id));
    }

    private sealed class FakeSessions : IPlaybackSessionRepository
    {
        public List<PlaybackSession> Saved { get; } = [];

        public Task SaveAsync(PlaybackSession session, CancellationToken cancellationToken = default)
        {
            Saved.Add(session);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<PlaybackSession>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PlaybackSession>>(Saved);
    }

    private sealed class FakeDevice : IDeviceIdentity
    {
        public string Id => "pc";

        public string Name => "My PC";
    }
}
