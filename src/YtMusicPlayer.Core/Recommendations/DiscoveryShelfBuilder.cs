using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Recommendations;

/// <summary>
/// Home shelves found through YouTube search and radio, in the spirit of YouTube Music's home page:
/// "Mixes from songs", an artist shelf, covers and remixes, long music videos, new artists.
/// </summary>
/// <remarks>
/// Seeds come from what the user played in the last months. Which artist and tracks are featured
/// rotates once a day, so the page changes from day to day. All requests run in parallel, and a
/// failed request only leaves its shelf out.
/// </remarks>
public sealed class DiscoveryShelfBuilder
{
    private const int ShelfLength = 16;
    private const int MinShelfLength = 4;
    private const int RadioLength = 25;

    private static readonly TimeSpan s_tasteWindow = TimeSpan.FromDays(90);
    private static readonly TimeSpan s_longVideo = TimeSpan.FromMinutes(20);

    // Words that mark a cover or remix in a video title.
    private static readonly string[] s_coverWords =
        ["cover", "remix", "nightcore", "acoustic", "piano", "version", "slowed", "sped up", "orchestral", "edit"];

    private readonly ILibraryRepository _library;
    private readonly ITrackSearchService _search;
    private readonly IRadioService _radio;
    private readonly TimeProvider _time;

    public DiscoveryShelfBuilder(ILibraryRepository library, ITrackSearchService search, IRadioService radio, TimeProvider time)
    {
        _library = library;
        _search = search;
        _radio = radio;
        _time = time;
    }

    public async Task<IReadOnlyList<FeedSection>> BuildAsync(CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow();
        var top = await _library.GetMostPlayedAsync(now - s_tasteWindow, 50, cancellationToken).ConfigureAwait(false);
        if (top.Count == 0)
        {
            return [];
        }

        var everPlayed = await _library.GetMostPlayedAsync(DateTimeOffset.MinValue, 5000, cancellationToken).ConfigureAwait(false);
        var played = everPlayed.Select(p => p.Track.Id).ToHashSet(StringComparer.Ordinal);

        // Artists heard more than once. One play is usually autoplay passing by, not a known artist.
        var knownArtists = everPlayed
            .GroupBy(p => p.Track.Artist, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Sum(p => p.PlayCount) > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var topTracks = top.Select(p => p.Track).ToList();
        var artists = top
            .GroupBy(p => p.Track.Artist, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name: g.First().Track.Artist, Plays: g.Sum(p => p.PlayCount)))
            .OrderByDescending(a => a.Plays)
            .Select(a => a.Name)
            .ToList();

        var day = DateOnly.FromDateTime(now.UtcDateTime).DayNumber;
        var spotlightArtist = Rotate(artists.Take(3), day).First();
        var songSeeds = Rotate(topTracks.Take(10), day).Take(4).ToList();
        var coverSeeds = Rotate(topTracks.Take(6), day + 1).Take(2).ToList();
        var longVideoArtists = Rotate(artists.Take(4), day + 2).Take(2).ToList();

        // Radios of songs a little further down the list lead to less obvious neighbours.
        var deepSeeds = Rotate(topTracks.Skip(10).Take(30), day + 3).Take(3).ToList();

        // Everything is requested at once; the page waits only for the slowest request.
        var songRadios = songSeeds.Select(seed => SafeAsync(() => _radio.GetRadioAsync(seed, RadioLength, cancellationToken))).ToList();
        var spotlight = SafeAsync(() => _search.SearchAsync(spotlightArtist, cancellationToken));
        var covers = coverSeeds
            .SelectMany(seed => new[] { $"{seed.Title} cover", $"{seed.Title} remix" })
            .Select(query => SafeAsync(() => _search.SearchAsync(query, cancellationToken)))
            .ToList();
        var deepRadios = deepSeeds.Select(seed => SafeAsync(() => _radio.GetRadioAsync(seed, RadioLength, cancellationToken))).ToList();
        var longVideos = longVideoArtists
            .Select(artist => SafeAsync(() => _search.SearchAsync($"{artist} 1 hour mix", cancellationToken)))
            .ToList();

        await Task.WhenAll(songRadios.Concat(deepRadios).Concat(covers).Concat(longVideos).Append(spotlight)).ConfigureAwait(false);

        var sections = new List<FeedSection>();
        var seedIds = topTracks.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);

        // Mostly songs the user has not heard yet, topped up with familiar ones.
        var radioSongs = Distinct(Interleave(songRadios.Select(t => t.Result))).Where(t => !seedIds.Contains(t.Id)).ToList();
        var songs = radioSongs.Where(t => !played.Contains(t.Id))
            .Concat(radioSongs.Where(t => played.Contains(t.Id)))
            .Take(ShelfLength)
            .ToList();
        AddShelf(sections, FeedSectionKind.SongsForYou, "shelf:songs", "Mixes from songs", songs);

        var artistTracks = spotlight.Result
            .Where(t => t.Artist.Length > 0
                && (t.Artist.Contains(spotlightArtist, StringComparison.OrdinalIgnoreCase)
                    || spotlightArtist.Contains(t.Artist, StringComparison.OrdinalIgnoreCase)))
            .Take(ShelfLength)
            .ToList();
        AddShelf(sections, FeedSectionKind.ArtistSpotlight, $"shelf:artist:{spotlightArtist}", spotlightArtist, artistTracks);

        // A cover is another video of the same song: not one of the user's originals, and marked as a cover in the title.
        var coverTracks = Distinct(Interleave(covers.Select(t => t.Result)))
            .Where(t => !seedIds.Contains(t.Id) && IsCoverOrRemix(t.Title))
            .Take(ShelfLength)
            .ToList();
        AddShelf(sections, FeedSectionKind.CoversAndRemixes, "shelf:covers", "Covers & remixes", coverTracks);

        var longTracks = Distinct(Interleave(longVideos.Select(t => t.Result)))
            .Where(t => t.Duration >= s_longVideo)
            .Take(ShelfLength)
            .ToList();
        AddShelf(sections, FeedSectionKind.LongVideos, "shelf:long", "Long music videos", longTracks);

        // New artists: one song from each artist the radios brought up that the user (almost) never played.
        // Real channel names only (no "Topic"-less blanks), and the deep radios first for variety.
        var newArtists = Distinct(Interleave(deepRadios.Concat(songRadios).Select(t => t.Result)))
            .Where(t => t.Artist.Length > 0 && !knownArtists.Contains(t.Artist) && !played.Contains(t.Id))
            .DistinctBy(t => t.Artist, StringComparer.OrdinalIgnoreCase)
            .Take(ShelfLength)
            .ToList();
        AddShelf(sections, FeedSectionKind.NewArtists, "shelf:new-artists", "New artists for you", newArtists);

        return sections;
    }

    private static void AddShelf(List<FeedSection> sections, FeedSectionKind kind, string id, string title, List<Track> tracks)
    {
        if (tracks.Count >= MinShelfLength)
        {
            sections.Add(new FeedSection(kind, [new Playlist(id, title, tracks, PlaylistSource.Generated, tracks[0].ThumbnailUrl)]));
        }
    }

    internal static bool IsCoverOrRemix(string title) =>
        s_coverWords.Any(word => title.Contains(word, StringComparison.OrdinalIgnoreCase));

    // Starts the list at a position that changes every day.
    private static IEnumerable<T> Rotate<T>(IEnumerable<T> items, int day)
    {
        var list = items.ToList();
        if (list.Count == 0)
        {
            return list;
        }

        var start = day % list.Count;
        return list.Skip(start).Concat(list.Take(start));
    }

    // One from each list in turn: no single source fills the whole shelf.
    private static IEnumerable<Track> Interleave(IEnumerable<IReadOnlyList<Track>> lists)
    {
        var sources = lists.ToList();
        var longest = sources.Count == 0 ? 0 : sources.Max(l => l.Count);
        for (var i = 0; i < longest; i++)
        {
            foreach (var list in sources.Where(l => i < l.Count))
            {
                yield return list[i];
            }
        }
    }

    private static IEnumerable<Track> Distinct(IEnumerable<Track> tracks) => tracks.DistinctBy(t => t.Id, StringComparer.Ordinal);

    // A failed search or radio leaves its shelf empty instead of breaking the whole page.
    private static async Task<IReadOnlyList<Track>> SafeAsync(Func<Task<IReadOnlyList<Track>>> load)
    {
        try
        {
            return await load().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return [];
        }
    }
}
