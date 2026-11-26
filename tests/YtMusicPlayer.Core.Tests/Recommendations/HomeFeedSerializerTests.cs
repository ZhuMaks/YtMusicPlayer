using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Recommendations;

namespace YtMusicPlayer.Core.Tests.Recommendations;

public class HomeFeedSerializerTests
{
    [Fact]
    public void RoundTrip_KeepsSectionsAndCommunityPlaylists()
    {
        var snapshot = new HomeFeedSnapshot(
            new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero),
            [new FeedSection(FeedSectionKind.Mixes, [new Playlist("m", "Mix", [new Track("a", "A", "X", TimeSpan.FromMinutes(3))])])],
            [new PlaylistInfo("PL1", "Best of X", null, "https://i.ytimg.com/x.jpg", PlaylistSource.Community, "Someone")]);

        var restored = HomeFeedSerializer.FromJson(HomeFeedSerializer.ToJson(snapshot));

        Assert.NotNull(restored);
        Assert.Equal("a", restored.Sections[0].Playlists[0].Tracks[0].Id);
        Assert.Equal(snapshot.CommunityPlaylists, restored.CommunityPlaylists);
    }

    [Fact]
    public void FileOfAnOlderVersion_WithoutCommunityPlaylists_IsStillRead()
    {
        const string Json = """{"builtAt":"2026-11-26T12:00:00+00:00","sections":[]}""";

        var restored = HomeFeedSerializer.FromJson(Json);

        Assert.NotNull(restored);
        Assert.Empty(restored.Sections);
        Assert.Null(restored.CommunityPlaylists);
    }
}
