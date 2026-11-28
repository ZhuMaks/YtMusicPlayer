using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Recommendations;
using YtMusicPlayer.Core.Tests.Fakes;

namespace YtMusicPlayer.Core.Tests.Recommendations;

public class DiscoveryShelfBuilderTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly Track s_song = new("a", "Song A", "Artist X", TimeSpan.FromMinutes(3));

    private readonly FakeLibrary _library = new();
    private readonly FakeRadio _radio = new();
    private readonly FakeSearch _search = new();

    private DiscoveryShelfBuilder CreateBuilder() => new(_library, _search, _radio, new FixedTimeProvider(s_now));

    private static Track T(string id, string title, string artist = "Someone", int minutes = 3) =>
        new(id, title, artist, TimeSpan.FromMinutes(minutes));

    private static FeedSection? Shelf(IReadOnlyList<FeedSection> sections, FeedSectionKind kind) =>
        sections.SingleOrDefault(s => s.Kind == kind);

    [Fact]
    public async Task WithoutHistory_ThereAreNoShelves()
    {
        Assert.Empty(await CreateBuilder().BuildAsync());
        Assert.Empty(_search.Queries);
    }

    [Fact]
    public async Task BuildsShelves_FromTheFavourites()
    {
        _library.Play(s_song, 5, s_now.AddDays(-1));
        _radio.Stations["a"] = [T("r1", "R1"), T("r2", "R2"), T("r3", "R3"), T("r4", "R4"), T("r5", "R5")];
        _search.Results["Artist X"] =
            [T("x1", "X1", "Artist X"), T("x2", "X2", "Artist X"), T("o1", "Other", "Somebody else"), T("x3", "X3", "Artist X"), T("x4", "X4", "Artist X")];
        _search.Results["Song A cover"] =
            [s_song, T("c1", "Song A (piano cover)"), T("c2", "Song A - Acoustic Version"), T("n1", "Song A lyrics")];
        _search.Results["Song A remix"] = [T("m1", "Song A Remix"), T("m2", "Song A (Nightcore)")];
        _search.Results["Artist X 1 hour mix"] =
            [T("l1", "1 hour", minutes: 60), T("l2", "Long", minutes: 25), T("s1", "Short", minutes: 4), T("l3", "Longer", minutes: 90), T("l4", "Mix", minutes: 30)];

        var sections = await CreateBuilder().BuildAsync();

        Assert.Equal(["r1", "r2", "r3", "r4", "r5"], Shelf(sections, FeedSectionKind.SongsForYou)!.Playlists[0].Tracks.Select(t => t.Id));

        var artist = Shelf(sections, FeedSectionKind.ArtistSpotlight)!.Playlists[0];
        Assert.Equal("Artist X", artist.Title);
        Assert.Equal(["x1", "x2", "x3", "x4"], artist.Tracks.Select(t => t.Id));

        // The original and a plain re-upload are not covers.
        var covers = Shelf(sections, FeedSectionKind.CoversAndRemixes)!.Playlists[0].Tracks.Select(t => t.Id).Order();
        Assert.Equal(["c1", "c2", "m1", "m2"], covers);

        var longVideos = Shelf(sections, FeedSectionKind.LongVideos)!.Playlists[0].Tracks.Select(t => t.Id).Order();
        Assert.Equal(["l1", "l2", "l3", "l4"], longVideos);
    }

    [Fact]
    public async Task NewArtists_AreOneSongEach_FromArtistsHardlyPlayed()
    {
        _library.Play(s_song, 5, s_now.AddDays(-1));
        _library.Play(T("k", "Known song", "Known"), 2, s_now.AddDays(-300));
        _library.Play(T("o", "Once", "New 3"), 1, s_now.AddDays(-200)); // heard once (autoplay): still new
        _radio.Stations["a"] =
        [
            T("n1", "N1", "New 1"), T("n2", "N2", "New 1"), // the same artist: only the first counts
            T("k2", "K2", "known"), // played before (any letter case): not new
            T("n3", "N3", "New 2"), T("n4", "N4", "New 3"), T("e1", "E1", ""), T("n5", "N5", "New 4"),
        ];

        var sections = await CreateBuilder().BuildAsync();

        var artists = Shelf(sections, FeedSectionKind.NewArtists)!.Playlists[0].Tracks;
        Assert.Equal(["n1", "n3", "n4", "n5"], artists.Select(t => t.Id));
    }

    [Fact]
    public async Task TooFewResults_LeaveTheShelfOut_AndFailuresDoNotBreakThePage()
    {
        _library.Play(s_song, 5, s_now.AddDays(-1));
        _radio.FailingSeeds.Add("a");
        _search.Results["Artist X"] = [T("x1", "X1", "Artist X")];

        var sections = await CreateBuilder().BuildAsync();

        Assert.Empty(sections);
    }

    [Theory]
    [InlineData("Song (Piano Cover)", true)]
    [InlineData("Song - Slowed + Reverb", true)]
    [InlineData("Song [Official Video]", false)]
    public void RecognizesCoversAndRemixes(string title, bool expected) =>
        Assert.Equal(expected, DiscoveryShelfBuilder.IsCoverOrRemix(title));

    private sealed class FakeSearch : ITrackSearchService
    {
        public Dictionary<string, List<Track>> Results { get; } = [];

        public List<string> Queries { get; } = [];

        public Task<IReadOnlyList<Track>> SearchAsync(string query, CancellationToken cancellationToken = default)
        {
            lock (Queries)
            {
                Queries.Add(query);
            }

            return Task.FromResult<IReadOnlyList<Track>>(Results.GetValueOrDefault(query) ?? []);
        }
    }
}
