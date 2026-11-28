using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Playback;
using YtMusicPlayer.Core.Tests.Fakes;

namespace YtMusicPlayer.Core.Tests.Playback;

// xUnit creates a new instance per test and disposes it afterwards.
public sealed class PlayerServiceTests : IDisposable
{
    private static readonly Track[] s_tracks =
    [
        new("a", "Track A", "Artist", TimeSpan.FromMinutes(3)),
        new("b", "Track B", "Artist", TimeSpan.FromMinutes(3)),
        new("c", "Track C", "Artist", TimeSpan.FromMinutes(3)),
    ];

    private readonly FakeAudioPlayer _player = new();
    private readonly FakeStreamResolver _resolver = new();
    private readonly PlayerService _service;

    public PlayerServiceTests()
    {
        _service = new PlayerService(new PlaybackQueue(new Random(1)), _resolver, _player, retryDelay: TimeSpan.Zero);
    }

    public void Dispose() => _service.Dispose();

    [Fact]
    public async Task PlayAsync_PlaysStartTrack()
    {
        await _service.PlayAsync(s_tracks, startIndex: 1);

        Assert.Equal("b", _player.PlayedTracks.Single().Id);
        Assert.Equal(PlaybackState.Playing, _service.State);
    }

    // Regression: the Android app used to dispose the service when its window closed, and the next
    // track crashed with ObjectDisposedException from the cancelled load's token source.
    [Fact]
    public async Task PlayAsync_AfterDispose_DoesNotCrash()
    {
        await _service.PlayAsync(s_tracks);
        _service.Dispose();

        var error = await Record.ExceptionAsync(() => _service.PlayAsync(s_tracks, startIndex: 1));

        Assert.Null(error);
    }

    [Fact]
    public async Task TrackEnd_AutoPlaysNextTrack()
    {
        await _service.PlayAsync(s_tracks);

        _player.FinishTrack();

        Assert.Equal(["a", "b"], _player.PlayedTracks.Select(t => t.Id));
    }

    [Fact]
    public async Task TrackEnd_OnLastTrack_WithRepeatOff_Stops()
    {
        await _service.PlayAsync(s_tracks, startIndex: 2);

        _player.FinishTrack();

        Assert.Single(_player.PlayedTracks);
        Assert.Equal(PlaybackState.Stopped, _service.State);
    }

    [Fact]
    public async Task TrackEnd_WithRepeatOne_ReplaysWithoutResolvingAgain()
    {
        await _service.PlayAsync(s_tracks);
        _service.Queue.RepeatMode = RepeatMode.One;
        var callsBefore = _resolver.CallCount;

        _player.FinishTrack();

        Assert.Equal(["a", "a"], _player.PlayedTracks.Select(t => t.Id));
        Assert.Equal(callsBefore, _resolver.CallCount);
    }

    [Fact]
    public async Task PlayAsync_PrefetchesNextTrack_SoNextStartsWithoutResolving()
    {
        await _service.PlayAsync(s_tracks);
        Assert.Equal(2, _resolver.CallCount); // current + prefetched next

        await _service.NextAsync();

        Assert.Equal("b", _player.PlayedTracks.Last().Id);
        Assert.Equal(3, _resolver.CallCount); // only the track after "b" was resolved
    }

    [Fact]
    public async Task NextWhileItsPrefetchStillRuns_WaitsForThatPrefetch_InsteadOfStartingOver()
    {
        _resolver.GatedIds.Add("b");
        await _service.PlayAsync(s_tracks); // "a" plays, the link of "b" is still on its way
        Assert.Equal(2, _resolver.CallCount);

        var next = _service.NextAsync();
        _resolver.Gate.SetResult();
        await next;

        Assert.Equal("b", _player.PlayedTracks.Last().Id);
        Assert.Equal(3, _resolver.CallCount); // "b" once (the prefetch) + the prefetch of "c"
    }

    [Fact]
    public async Task PrefetchFailure_DoesNotReportAnError()
    {
        _resolver.FailingIds.Add("b");
        var failures = 0;
        _service.PlaybackFailed += (_, _) => failures++;

        await _service.PlayAsync(s_tracks);

        Assert.Equal(0, failures);
        Assert.Equal(PlaybackState.Playing, _service.State);
    }

    [Fact]
    public async Task TogglePlayPause_PausesAndResumes()
    {
        await _service.PlayAsync(s_tracks);

        await _service.TogglePlayPauseAsync();
        Assert.Equal(PlaybackState.Paused, _service.State);

        await _service.TogglePlayPauseAsync();
        Assert.Equal(PlaybackState.Playing, _service.State);
    }

    [Fact]
    public async Task PreviousAsync_AfterThreeSeconds_RestartsCurrentTrack()
    {
        await _service.PlayAsync(s_tracks, startIndex: 1);
        _player.Position = TimeSpan.FromSeconds(30);

        await _service.PreviousAsync();

        Assert.Equal(TimeSpan.Zero, _player.Position);
        Assert.Equal("b", _service.Queue.Current?.Id);
    }

    [Fact]
    public async Task PreviousAsync_AtTrackStart_GoesToPreviousTrack()
    {
        await _service.PlayAsync(s_tracks, startIndex: 1);

        await _service.PreviousAsync();

        Assert.Equal("a", _player.PlayedTracks.Last().Id);
    }

    [Fact]
    public async Task SystemMediaKeys_SwitchTracks()
    {
        await _service.PlayAsync(s_tracks);

        _player.PressSystemNext();
        Assert.Equal("b", _player.PlayedTracks.Last().Id);

        _player.PressSystemPrevious();
        Assert.Equal("a", _player.PlayedTracks.Last().Id);
    }

    [Fact]
    public async Task ResolverFailure_RaisesPlaybackFailed_AndDoesNotThrow()
    {
        _resolver.FailingIds.Add("a");
        PlaybackErrorEventArgs? error = null;
        _service.PlaybackFailed += (_, e) => error = e;

        await _service.PlayAsync(s_tracks);

        // The user picked this track: report it and stay on it, never jump to something else.
        Assert.Equal("a", error?.Track.Id);
        Assert.False(error?.SkippedToNext);
        Assert.Empty(_player.PlayedTracks);
        Assert.Equal("a", _service.Queue.Current?.Id);
    }

    [Fact]
    public async Task BrokenTrackReachedAutomatically_IsSkipped()
    {
        _resolver.FailingIds.Add("b");
        PlaybackErrorEventArgs? error = null;
        _service.PlaybackFailed += (_, e) => error = e;
        await _service.PlayAsync(s_tracks);

        _player.FinishTrack(); // "a" ends -> "b" is broken -> "c" plays

        Assert.True(error?.SkippedToNext);
        Assert.Equal(["a", "c"], _player.PlayedTracks.Select(t => t.Id));
    }

    [Fact]
    public async Task ManyBrokenTracksInARow_StopSkipping()
    {
        var tracks = Enumerable.Range(0, 6).Select(i => new Track($"t{i}", $"T{i}", "X", TimeSpan.FromMinutes(3))).ToList();
        foreach (var track in tracks)
        {
            _resolver.FailingIds.Add(track.Id);
        }

        _resolver.FailingIds.Remove("t0");
        var failures = 0;
        _service.PlaybackFailed += (_, _) => failures++;
        await _service.PlayAsync(tracks);

        _player.FinishTrack(); // t1, t2, t3 fail -> stop there

        Assert.Equal(3, failures);
        Assert.Equal(["t0"], _player.PlayedTracks.Select(t => t.Id));
        Assert.Equal("t3", _service.Queue.Current?.Id);
    }

    [Fact]
    public async Task BrokenLastTrack_IsNotSkippedAnywhere()
    {
        _resolver.FailingIds.Add("c");
        PlaybackErrorEventArgs? error = null;
        _service.PlaybackFailed += (_, e) => error = e;

        await _service.PlayAsync(s_tracks, startIndex: 1);
        _player.FinishTrack();

        Assert.False(error?.SkippedToNext);
        Assert.Equal("c", _service.Queue.Current?.Id);
    }

    [Theory]
    [InlineData(60, 10, 70)]
    [InlineData(60, -10, 50)]
    [InlineData(5, -10, 0)] // not before the start
    [InlineData(175, 10, 180)] // not past the end (tracks are 3 minutes long)
    public async Task SeekBy_MovesRelativeToPosition_WithinTrack(int positionSeconds, int deltaSeconds, int expectedSeconds)
    {
        await _service.PlayAsync(s_tracks);
        await _service.SeekAsync(TimeSpan.FromSeconds(positionSeconds));

        await _service.SeekByAsync(TimeSpan.FromSeconds(deltaSeconds));

        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), _service.Position);
    }

    [Fact]
    public async Task PlayFailingOnce_IsRetriedWithFreshStream()
    {
        var failures = 0;
        _service.PlaybackFailed += (_, _) => failures++;
        _player.FailNextPlays = 1;

        await _service.PlayAsync(s_tracks);

        Assert.Equal(0, failures);
        Assert.Equal(PlaybackState.Playing, _service.State);
        Assert.Equal(["a"], _player.PlayedTracks.Select(t => t.Id));
    }

    [Fact]
    public async Task PlayFailingTwice_IsReported()
    {
        PlaybackErrorEventArgs? error = null;
        _service.PlaybackFailed += (_, e) => error = e;
        _player.FailNextPlays = 2;

        await _service.PlayAsync(s_tracks);

        Assert.Equal("a", error?.Track.Id);
        Assert.Empty(_player.PlayedTracks);
    }

    [Fact]
    public async Task StreamBreakingMidTrack_ResumesFromSamePosition()
    {
        await _service.PlayAsync(s_tracks);
        await _service.SeekAsync(TimeSpan.FromSeconds(60));
        var resolvesBefore = _resolver.CallCount;

        _player.FailPlayback();
        await Task.Yield();

        Assert.Equal(["a", "a"], _player.PlayedTracks.Select(t => t.Id));
        Assert.Equal(TimeSpan.FromSeconds(60), _service.Position);
        Assert.True(_resolver.CallCount > resolvesBefore); // a fresh link was requested
    }

    [Fact]
    public async Task StreamBreakingTwice_IsReported()
    {
        var failures = 0;
        _service.PlaybackFailed += (_, _) => failures++;
        await _service.PlayAsync(s_tracks);

        _player.FailPlayback();
        await Task.Yield();
        _player.FailPlayback();

        Assert.Equal(1, failures);
        Assert.Equal(PlaybackState.Failed, _service.State);
    }
}
