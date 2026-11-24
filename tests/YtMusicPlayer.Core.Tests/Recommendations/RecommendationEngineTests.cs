using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Recommendations;
using YtMusicPlayer.Core.Tests.Fakes;

namespace YtMusicPlayer.Core.Tests.Recommendations;

public class RecommendationEngineTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeLibrary _library = new();
    private readonly FakeRadio _radio = new();
    private readonly FixedTimeProvider _time = new(s_now);

    [Fact]
    public async Task EmptyLibrary_GivesEmptyFeed_WithoutRadioRequests()
    {
        var feed = await CreateEngine().BuildHomeFeedAsync();

        Assert.Empty(feed);
        Assert.Empty(_radio.Requests);
    }

    [Fact]
    public async Task DailyMixes_FollowTopArtists_InScoreOrder()
    {
        var a1 = T("a1", "Artist A");
        var b1 = T("b1", "Artist B");
        _library.Play(a1, 5, s_now.AddDays(-1));
        _library.Play(b1, 2, s_now.AddDays(-1));
        _radio.Stations["a1"] = [T("ra1", "X"), T("ra2", "Y")];
        _radio.Stations["b1"] = [T("rb1", "Z")];

        var mixes = Section(await CreateEngine().BuildHomeFeedAsync(), FeedSectionKind.Mixes);

        Assert.Equal("Daily Mix 1", mixes[0].Title);
        Assert.Equal(["a1", "ra1", "ra2"], mixes[0].Tracks.Select(t => t.Id).Order());
        Assert.Equal(["b1", "rb1"], mixes[1].Tracks.Select(t => t.Id).Order());
        Assert.All(mixes, m => Assert.Equal(PlaylistSource.Generated, m.Source));
    }

    [Fact]
    public async Task LikedTrack_OutweighsSinglePlay()
    {
        var a1 = T("a1", "Artist A");
        var b1 = T("b1", "Artist B");
        _library.Play(a1, 1, s_now.AddDays(-1));
        _library.Liked.Add(b1);

        var mixes = Section(await CreateEngine().BuildHomeFeedAsync(), FeedSectionKind.Mixes);

        Assert.Contains(mixes[0].Tracks, t => t.Id == "b1");
    }

    [Fact]
    public async Task RecentPlays_WeighMoreThanOldOnes()
    {
        var old = T("old", "Old Artist");
        var fresh = T("new", "New Artist");
        _library.Play(old, 4, s_now.AddDays(-60)); // within a year: 4 x 0.25 = 1
        _library.Play(fresh, 2, s_now.AddDays(-1)); // last month: 2

        var mixes = Section(await CreateEngine().BuildHomeFeedAsync(), FeedSectionKind.Mixes);

        Assert.Equal("new", mixes[0].Tracks.Single(t => t.Id is "new" or "old").Id);
    }

    [Fact]
    public async Task ImportedOldHistory_AloneStillGivesMixes()
    {
        _library.Play(T("old", "Old Artist"), 3, s_now.AddYears(-2));

        var mixes = Section(await CreateEngine().BuildHomeFeedAsync(), FeedSectionKind.Mixes);

        Assert.Contains(mixes[0].Tracks, t => t.Id == "old");
    }

    [Fact]
    public async Task TopAndForgottenMixes_ComeFromHistory()
    {
        for (var i = 0; i < 6; i++)
        {
            _library.Play(T($"fav{i}", $"Artist {i}"), 5, s_now.AddDays(-90)); // loved long ago
            _library.Play(T($"now{i}", $"Artist {i}"), 2, s_now.AddDays(-2)); // played lately
        }

        var mixes = Section(await CreateEngine().BuildHomeFeedAsync(), FeedSectionKind.Mixes);

        var top = Assert.Single(mixes, m => m.Id == "mix:top");
        Assert.Equal(12, top.Tracks.Count);
        var forgotten = Assert.Single(mixes, m => m.Id == "mix:forgotten");
        Assert.All(forgotten.Tracks, t => Assert.StartsWith("fav", t.Id, StringComparison.Ordinal));
    }

    [Fact]
    public async Task DiscoverMix_ContainsOnlyNeverPlayedTracks()
    {
        var liked = T("l1", "Artist A");
        var played = T("p1", "Artist B");
        _library.Liked.Add(liked);
        _library.Play(played, 1, s_now.AddDays(-200)); // played long ago still counts as known
        _radio.Stations["l1"] = [played, T("new1", "C"), T("new2", "D")];

        var mixes = Section(await CreateEngine().BuildHomeFeedAsync(), FeedSectionKind.Mixes);
        var discover = Assert.Single(mixes, m => m.Id == "mix:discover");

        Assert.Equal(["new1", "new2"], discover.Tracks.Select(t => t.Id).Order());
    }

    [Fact]
    public async Task SameSeed_IsRequestedOnlyOnce()
    {
        var a1 = T("a1", "Artist A");
        _library.Play(a1, 3, s_now.AddDays(-1));
        _library.Liked.Add(a1);
        _radio.Stations["a1"] = [T("r1", "X")];

        await CreateEngine().BuildHomeFeedAsync();

        // Daily Mix, Discover and the artist radio all start from a1.
        Assert.Equal(["a1"], _radio.Requests);
    }

    [Fact]
    public async Task FailingRadio_DoesNotBreakFeed()
    {
        var a1 = T("a1", "Artist A");
        var b1 = T("b1", "Artist B");
        _library.Play(a1, 3, s_now.AddDays(-1));
        _library.Play(b1, 2, s_now.AddDays(-1));
        _radio.FailingSeeds.Add("a1");
        _radio.Stations["b1"] = [T("rb1", "Z")];

        var feed = await CreateEngine().BuildHomeFeedAsync();

        var radios = Section(feed, FeedSectionKind.ArtistRadios);
        Assert.Equal("Artist B Radio", Assert.Single(radios).Title);
    }

    [Fact]
    public async Task DailyShuffle_IsStableWithinDay_AndChangesNextDay()
    {
        var seed = T("s", "Artist A");
        _library.Play(seed, 3, s_now.AddDays(-1));
        _radio.Stations["s"] = Enumerable.Range(0, 30).Select(i => T($"r{i}", $"Other {i}")).ToList();

        var morning = await DailyMixOrderAsync();
        _time.Now = s_now.AddHours(5);
        var evening = await DailyMixOrderAsync();
        _time.Now = s_now.AddDays(1);
        var tomorrow = await DailyMixOrderAsync();

        Assert.Equal(morning, evening);
        Assert.NotEqual(morning, tomorrow);
    }

    [Fact]
    public async Task BecauseYouListened_UsesLatestTracks_OnePerArtist()
    {
        var older = T("a1", "Artist A");
        var newer = T("a2", "Artist A");
        var other = T("b1", "Artist B");
        _library.Play(older, 1, s_now.AddHours(-3));
        _library.Play(other, 1, s_now.AddHours(-2));
        _library.Play(newer, 1, s_now.AddHours(-1));
        foreach (var id in new[] { "a1", "a2", "b1" })
        {
            _radio.Stations[id] = [T($"r-{id}", "X")];
        }

        var shelf = Section(await CreateEngine().BuildHomeFeedAsync(), FeedSectionKind.BecauseYouListened);

        Assert.Equal(["mix:because:a2", "mix:because:b1"], shelf.Select(p => p.Id));
        Assert.Equal("a2", shelf[0].Tracks[0].Id);
    }

    [Fact]
    public async Task VeryOldHistory_WeighsLessThanLastYear()
    {
        var ancient = T("ancient", "Ancient Artist");
        var lastYear = T("year", "Year Artist");
        _library.Play(ancient, 30, s_now.AddYears(-5)); // 30 x 0.05 = 1.5
        _library.Play(lastYear, 8, s_now.AddDays(-200)); // 8 x 0.25 = 2

        var mixes = Section(await CreateEngine().BuildHomeFeedAsync(), FeedSectionKind.Mixes);

        Assert.Contains(mixes[0].Tracks, t => t.Id == "year");
    }

    [Fact]
    public async Task NewForYou_HasOnlyUnknownTracks()
    {
        var a1 = T("a1", "Artist A");
        var a2 = T("a2", "Artist A");
        _library.Play(a1, 5, s_now.AddDays(-1));
        _library.Play(a2, 3, s_now.AddDays(-1));
        _radio.Stations["a2"] = [a1, T("fresh1", "X"), T("fresh2", "Y")];

        var shelf = Section(await CreateEngine().BuildHomeFeedAsync(), FeedSectionKind.NewForYou);

        Assert.Equal(["fresh1", "fresh2"], Assert.Single(shelf).Tracks.Select(t => t.Id).Order());
    }

    [Fact]
    public async Task OnRepeat_HasTracksPlayedTwiceInTwoWeeks()
    {
        for (var i = 0; i < 5; i++)
        {
            _library.Play(T($"rep{i}", $"Artist {i}"), 2, s_now.AddDays(-3));
        }

        _library.Play(T("once", "Other"), 1, s_now.AddDays(-3));
        _library.Play(T("old", "Other"), 5, s_now.AddDays(-20));

        var mixes = Section(await CreateEngine().BuildHomeFeedAsync(), FeedSectionKind.Mixes);

        var onRepeat = Assert.Single(mixes, m => m.Id == "mix:onrepeat");
        Assert.Equal(5, onRepeat.Tracks.Count);
        Assert.All(onRepeat.Tracks, t => Assert.StartsWith("rep", t.Id, StringComparison.Ordinal));
    }

    [Fact]
    public async Task LikedMix_MixesLikesWithSimilarTracks()
    {
        foreach (var id in new[] { "l1", "l2", "l3" })
        {
            _library.Liked.Add(T(id, $"Artist {id}"));
            _radio.Stations[id] = [T($"sim-{id}", "X")];
        }

        var mixes = Section(await CreateEngine().BuildHomeFeedAsync(), FeedSectionKind.Mixes);

        var liked = Assert.Single(mixes, m => m.Id == "mix:liked");
        Assert.Equal(["l1", "l2", "l3", "sim-l1", "sim-l2", "sim-l3"], liked.Tracks.Select(t => t.Id).Order());
    }

    [Fact]
    public async Task DaypartMix_UsesPlaysFromTheSameTimeOfDay()
    {
        // s_now is 12:00 UTC -> afternoon.
        var afternoon = T("noon", "Artist A");
        var night = T("night", "Artist B");
        _library.Play(afternoon, 5, new DateTimeOffset(2026, 11, 20, 14, 0, 0, TimeSpan.Zero));
        _library.Play(night, 9, new DateTimeOffset(2026, 11, 20, 2, 0, 0, TimeSpan.Zero));

        var mixes = Section(await CreateEngine().BuildHomeFeedAsync(), FeedSectionKind.Mixes);

        var daypart = Assert.Single(mixes, m => m.Id.StartsWith("mix:daypart:", StringComparison.Ordinal));
        Assert.Equal("mix:daypart:Afternoon", daypart.Id);
        Assert.Contains(daypart.Tracks, t => t.Id == "noon");
        Assert.DoesNotContain(daypart.Tracks, t => t.Id == "night");
    }

    private async Task<List<string>> DailyMixOrderAsync() =>
        Section(await CreateEngine().BuildHomeFeedAsync(), FeedSectionKind.Mixes)[0].Tracks.Select(t => t.Id).ToList();

    private RecommendationEngine CreateEngine() => new(_library, _radio, _time);

    private static IReadOnlyList<Playlist> Section(IReadOnlyList<FeedSection> feed, FeedSectionKind kind) =>
        feed.Single(s => s.Kind == kind).Playlists;

    private static Track T(string id, string artist) => new(id, $"Song {id}", artist, TimeSpan.FromMinutes(3));
}
