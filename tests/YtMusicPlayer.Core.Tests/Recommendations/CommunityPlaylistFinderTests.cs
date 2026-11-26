using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Recommendations;
using YtMusicPlayer.Core.Tests.Fakes;

namespace YtMusicPlayer.Core.Tests.Recommendations;

public class CommunityPlaylistFinderTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeLibrary _library = new();
    private readonly FakePlaylistSearch _search = new();

    private CommunityPlaylistFinder CreateFinder() => new(_library, _search, new FixedTimeProvider(s_now));

    private static PlaylistInfo P(string id) => new(id, $"Playlist {id}", null, null, PlaylistSource.Community, "Someone");

    [Fact]
    public async Task WithoutHistory_FindsNothing_AndDoesNotSearch()
    {
        Assert.Empty(await CreateFinder().FindAsync());
        Assert.Empty(_search.Queries);
    }

    [Fact]
    public async Task SearchesTheFavouriteArtists_AndTakesTurns()
    {
        _library.Play(new Track("a", "A", "Artist X", TimeSpan.FromMinutes(3)), 5, s_now.AddDays(-1));
        _library.Play(new Track("b", "B", "Artist Y", TimeSpan.FromMinutes(3)), 3, s_now.AddDays(-1));
        _search.Results["Artist X"] = [P("x1"), P("x2"), P("shared")];
        _search.Results["Artist Y"] = [P("y1"), P("shared")];

        var playlists = await CreateFinder().FindAsync();

        Assert.Equal(["Artist X", "Artist Y"], _search.Queries.Order());

        // One from each artist in turn (which artist starts rotates daily); a playlist found twice is shown once.
        Assert.Equal(["shared", "x1", "x2", "y1"], playlists.Select(p => p.Id).Order());
        Assert.NotEqual(playlists[0].Id[0], playlists[1].Id[0]);
    }

    [Fact]
    public async Task AFailedSearch_OnlyLeavesItsPlaylistsOut()
    {
        _library.Play(new Track("a", "A", "Artist X", TimeSpan.FromMinutes(3)), 5, s_now.AddDays(-1));
        _library.Play(new Track("b", "B", "Artist Y", TimeSpan.FromMinutes(3)), 3, s_now.AddDays(-1));
        _search.Failing.Add("Artist X");
        _search.Results["Artist Y"] = [P("y1")];

        var playlists = await CreateFinder().FindAsync();

        Assert.Equal(["y1"], playlists.Select(p => p.Id));
    }

    private sealed class FakePlaylistSearch : IPlaylistSearchService
    {
        public Dictionary<string, IReadOnlyList<PlaylistInfo>> Results { get; } = [];

        public HashSet<string> Failing { get; } = [];

        public List<string> Queries { get; } = [];

        public Task<IReadOnlyList<PlaylistInfo>> SearchPlaylistsAsync(string query, int maxResults, CancellationToken cancellationToken = default)
        {
            lock (Queries)
            {
                Queries.Add(query);
            }

            return Failing.Contains(query)
                ? Task.FromException<IReadOnlyList<PlaylistInfo>>(new HttpRequestException("offline"))
                : Task.FromResult(Results.TryGetValue(query, out var found) ? found : (IReadOnlyList<PlaylistInfo>)[]);
        }

        public Task<IReadOnlyList<Track>> GetTracksAsync(string playlistId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Track>>([]);
    }
}
