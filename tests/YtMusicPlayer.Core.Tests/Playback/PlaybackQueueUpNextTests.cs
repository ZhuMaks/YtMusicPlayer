using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Playback;

namespace YtMusicPlayer.Core.Tests.Playback;

public class PlaybackQueueUpNextTests
{
    private static readonly Track[] s_tracks =
    [
        new("a", "A", "X", TimeSpan.FromMinutes(3)),
        new("b", "B", "X", TimeSpan.FromMinutes(3)),
        new("c", "C", "X", TimeSpan.FromMinutes(3)),
        new("d", "D", "X", TimeSpan.FromMinutes(3)),
    ];

    [Fact]
    public void Upcoming_ListsTracksAfterCurrent()
    {
        var queue = new PlaybackQueue();
        queue.Load(s_tracks, startIndex: 1);

        Assert.Equal(["c", "d"], queue.Upcoming.Select(t => t.Id));
    }

    [Fact]
    public void History_ListsTracksBeforeCurrent_AndStaysAfterMovingOn()
    {
        var queue = new PlaybackQueue();
        queue.Load(s_tracks, startIndex: 1);
        queue.MoveNext();

        Assert.Equal(["a", "b"], queue.History.Select(t => t.Id));
        Assert.Equal("c", queue.Current?.Id);
    }

    [Fact]
    public void JumpToHistory_GoesBack_AndKeepsTheRestOfTheQueue()
    {
        var queue = new PlaybackQueue();
        queue.Load(s_tracks, startIndex: 2);

        var current = queue.JumpToHistory(0);

        Assert.Equal("a", current?.Id);
        Assert.Empty(queue.History);
        Assert.Equal(["b", "c", "d"], queue.Upcoming.Select(t => t.Id));
    }

    [Fact]
    public void JumpToHistory_OutOfRange_Throws()
    {
        var queue = new PlaybackQueue();
        queue.Load(s_tracks, startIndex: 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => queue.JumpToHistory(1));
    }

    [Fact]
    public void JumpToUpcoming_SelectsThatTrack()
    {
        var queue = new PlaybackQueue();
        queue.Load(s_tracks);

        var current = queue.JumpToUpcoming(1);

        Assert.Equal("c", current?.Id);
        Assert.Equal(["d"], queue.Upcoming.Select(t => t.Id));
    }

    [Fact]
    public void JumpToUpcoming_OutOfRange_Throws()
    {
        var queue = new PlaybackQueue();
        queue.Load(s_tracks, startIndex: 3);

        Assert.Throws<ArgumentOutOfRangeException>(() => queue.JumpToUpcoming(0));
    }

    [Fact]
    public void EnqueueRange_SkipsDuplicates_AndRaisesChanged()
    {
        var queue = new PlaybackQueue();
        queue.Load(s_tracks[..2]);
        var changes = 0;
        queue.Changed += (_, _) => changes++;

        var added = queue.EnqueueRange([s_tracks[1], s_tracks[2], s_tracks[2], s_tracks[3]]);

        Assert.Equal(2, added);
        Assert.Equal(["b", "c", "d"], queue.Upcoming.Select(t => t.Id));
        Assert.Equal(1, changes);
    }

    [Fact]
    public void EnqueueRange_IntoEmptyQueue_SelectsFirstTrack()
    {
        var queue = new PlaybackQueue();

        queue.EnqueueRange(s_tracks);

        Assert.Equal("a", queue.Current?.Id);
    }

    [Fact]
    public void RemoveUpcoming_SkipsTheTrack_AndKeepsItOutAfterShuffle()
    {
        var queue = new PlaybackQueue(new Random(3));
        queue.Load(s_tracks);

        Assert.True(queue.RemoveUpcoming("c"));
        Assert.Equal(["b", "d"], queue.Upcoming.Select(t => t.Id));

        queue.SetShuffle(true);
        queue.SetShuffle(false);
        Assert.DoesNotContain(queue.Upcoming, t => t.Id == "c");

        // Autoplay can't sneak it back in: it is still known to the queue.
        Assert.Equal(0, queue.EnqueueRange([s_tracks[2]]));
    }

    [Fact]
    public void RemoveUpcoming_DoesNotTouchCurrentTrack()
    {
        var queue = new PlaybackQueue();
        queue.Load(s_tracks);

        Assert.False(queue.RemoveUpcoming("a"));
        Assert.Equal("a", queue.Current?.Id);
    }

    [Fact]
    public void PlayNext_InsertsAfterCurrent_OrMovesUpcomingTrack()
    {
        var queue = new PlaybackQueue();
        queue.Load(s_tracks);

        queue.PlayNext(s_tracks[3]); // already upcoming: moved
        queue.PlayNext(new Track("new", "New", "X", TimeSpan.FromMinutes(3)));

        Assert.Equal(["new", "d", "b", "c"], queue.Upcoming.Select(t => t.Id));
    }

    [Fact]
    public void LoadingAnotherOneTrackList_RaisesCurrentChanged()
    {
        // Regression: starting a radio twice in a row (both at position 0) left the UI on the old track.
        var queue = new PlaybackQueue();
        var changes = new List<string?>();
        queue.CurrentChanged += (_, track) => changes.Add(track?.Id);

        queue.Load([s_tracks[0]]);
        queue.Load([s_tracks[1]]);

        Assert.Equal(["a", "b"], changes);
        Assert.Equal("b", queue.Current?.Id);
    }

    [Fact]
    public void ReorderUpcoming_PutsTracksInTheGivenOrder_CurrentKeepsPlaying()
    {
        var queue = new PlaybackQueue();
        queue.Load(s_tracks);
        var changes = 0;
        queue.Changed += (_, _) => changes++;

        queue.ReorderUpcoming(["d", "b", "c"]);

        Assert.Equal("a", queue.Current?.Id);
        Assert.Equal(["d", "b", "c"], queue.Upcoming.Select(t => t.Id));
        Assert.Equal(1, changes);
        Assert.Equal("d", queue.MoveNext()?.Id);
    }

    [Fact]
    public void ReorderUpcoming_PartialList_KeepsTheRestAfterIt()
    {
        // The UI shows only the start of a long queue; tracks beyond it must not get lost.
        var queue = new PlaybackQueue();
        queue.Load(s_tracks);

        queue.ReorderUpcoming(["c", "unknown"]);

        Assert.Equal(["c", "b", "d"], queue.Upcoming.Select(t => t.Id));
    }

    [Fact]
    public void ReorderUpcoming_IgnoresTheCurrentTrack()
    {
        var queue = new PlaybackQueue();
        queue.Load(s_tracks, startIndex: 1);

        queue.ReorderUpcoming(["b", "d", "c"]);

        Assert.Equal("b", queue.Current?.Id);
        Assert.Equal(["d", "c"], queue.Upcoming.Select(t => t.Id));
    }
}
