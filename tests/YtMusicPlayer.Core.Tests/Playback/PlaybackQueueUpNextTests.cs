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
}
