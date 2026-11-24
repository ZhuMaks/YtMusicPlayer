using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Playback;

namespace YtMusicPlayer.Core.Tests.Playback;

public class PlaybackQueueTests
{
    private static readonly Track[] s_tracks =
    [
        new("a", "Track A", "Artist", TimeSpan.FromMinutes(3)),
        new("b", "Track B", "Artist", TimeSpan.FromMinutes(3)),
        new("c", "Track C", "Artist", TimeSpan.FromMinutes(3)),
        new("d", "Track D", "Artist", TimeSpan.FromMinutes(3)),
    ];

    // Seeded Random makes shuffle deterministic, so tests never flake.
    private static PlaybackQueue CreateQueue() => new(new Random(42));

    [Fact]
    public void Load_SelectsStartTrack()
    {
        var queue = CreateQueue();

        queue.Load(s_tracks, startIndex: 2);

        Assert.Equal("c", queue.Current?.Id);
    }

    [Fact]
    public void Load_EmptyList_HasNoCurrentTrack()
    {
        var queue = CreateQueue();

        queue.Load([]);

        Assert.Null(queue.Current);
        Assert.Null(queue.MoveNext());
    }

    [Fact]
    public void MoveNext_AdvancesInOrder()
    {
        var queue = CreateQueue();
        queue.Load(s_tracks);

        Assert.Equal("b", queue.MoveNext()?.Id);
        Assert.Equal("c", queue.MoveNext()?.Id);
    }

    [Fact]
    public void MoveNext_AtEnd_WithRepeatOff_ReturnsNull()
    {
        var queue = CreateQueue();
        queue.Load(s_tracks, startIndex: 3);

        Assert.Null(queue.MoveNext());
    }

    [Fact]
    public void MoveNext_AtEnd_WithRepeatAll_WrapsToFirst()
    {
        var queue = CreateQueue();
        queue.Load(s_tracks, startIndex: 3);
        queue.RepeatMode = RepeatMode.All;

        Assert.Equal("a", queue.MoveNext()?.Id);
    }

    [Fact]
    public void MoveNext_WithRepeatOne_RepeatsOnlyWhenTrackEnds()
    {
        var queue = CreateQueue();
        queue.Load(s_tracks);
        queue.RepeatMode = RepeatMode.One;

        Assert.Equal("a", queue.MoveNext(userInitiated: false)?.Id);
        Assert.Equal("b", queue.MoveNext(userInitiated: true)?.Id);
    }

    [Fact]
    public void MovePrevious_AtStart_WithRepeatOff_StaysOnFirst()
    {
        var queue = CreateQueue();
        queue.Load(s_tracks);

        Assert.Equal("a", queue.MovePrevious()?.Id);
    }

    [Fact]
    public void SetShuffle_KeepsCurrentTrack_AndContainsAllTracks()
    {
        var queue = CreateQueue();
        queue.Load(s_tracks, startIndex: 1);

        queue.SetShuffle(true);

        var playedIds = new List<string> { queue.Current!.Id };
        while (queue.MoveNext() is { } next)
        {
            playedIds.Add(next.Id);
        }

        Assert.Equal("b", playedIds[0]);
        Assert.Equal(s_tracks.Select(t => t.Id).Order(), playedIds.Order());
    }

    [Fact]
    public void SetShuffle_Off_RestoresOriginalOrder()
    {
        var queue = CreateQueue();
        queue.Load(s_tracks);
        queue.SetShuffle(true);

        queue.SetShuffle(false);

        Assert.Equal("a", queue.Current?.Id);
        Assert.Equal("b", queue.MoveNext()?.Id);
    }

    [Theory]
    [InlineData(RepeatMode.Off, 3, null)]
    [InlineData(RepeatMode.All, 3, "a")]
    [InlineData(RepeatMode.One, 1, "b")]
    [InlineData(RepeatMode.Off, 1, "c")]
    public void PeekNext_ReturnsTrackAfterCurrent_WithoutMoving(RepeatMode repeat, int start, string? expected)
    {
        var queue = CreateQueue();
        queue.Load(s_tracks, start);
        queue.RepeatMode = repeat;

        Assert.Equal(expected, queue.PeekNext()?.Id);
        Assert.Equal(s_tracks[start].Id, queue.Current?.Id);
    }

    [Fact]
    public void CurrentChanged_IsRaised_WhenTrackChanges()
    {
        var queue = CreateQueue();
        queue.Load(s_tracks);
        Track? reported = null;
        queue.CurrentChanged += (_, track) => reported = track;

        queue.MoveNext();

        Assert.Equal("b", reported?.Id);
    }
}
