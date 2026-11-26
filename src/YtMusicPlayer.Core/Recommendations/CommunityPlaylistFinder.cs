using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Recommendations;

/// <summary>
/// "Playlists from the community": public YouTube playlists that other people made with the
/// artists the user listens to most - the home shelf YouTube Music shows next to its own mixes.
/// </summary>
/// <remarks>
/// The artists come from the last months of listening and rotate once a day, so the shelf changes.
/// The searches run in parallel; a failed one only leaves its playlists out.
/// </remarks>
public sealed class CommunityPlaylistFinder
{
    public const int ShelfLength = 16;

    private const int ArtistCount = 4;
    private const int PerArtist = 6;

    private static readonly TimeSpan s_tasteWindow = TimeSpan.FromDays(90);

    private readonly ILibraryRepository _library;
    private readonly IPlaylistSearchService _search;
    private readonly TimeProvider _time;

    public CommunityPlaylistFinder(ILibraryRepository library, IPlaylistSearchService search, TimeProvider time)
    {
        _library = library;
        _search = search;
        _time = time;
    }

    public async Task<IReadOnlyList<PlaylistInfo>> FindAsync(CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow();
        var top = await _library.GetMostPlayedAsync(now - s_tasteWindow, 50, cancellationToken).ConfigureAwait(false);

        var artists = top
            .Where(p => p.Track.Artist.Length > 0)
            .GroupBy(p => p.Track.Artist, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name: g.First().Track.Artist, Plays: g.Sum(p => p.PlayCount)))
            .OrderByDescending(a => a.Plays)
            .Select(a => a.Name)
            .Take(ArtistCount * 2)
            .ToList();
        if (artists.Count == 0)
        {
            return [];
        }

        // A different set of the favourite artists every day.
        var day = DateOnly.FromDateTime(now.UtcDateTime).DayNumber;
        var start = day % artists.Count;
        var chosen = artists.Skip(start).Concat(artists.Take(start)).Take(ArtistCount).ToList();

        var searches = chosen.Select(artist => SafeAsync(() => _search.SearchPlaylistsAsync(artist, PerArtist, cancellationToken))).ToList();
        var results = await Task.WhenAll(searches).ConfigureAwait(false);

        // One from each artist in turn, so no single artist fills the shelf.
        var longest = results.Length == 0 ? 0 : results.Max(r => r.Count);
        return Enumerable.Range(0, longest)
            .SelectMany(i => results.Where(r => i < r.Count).Select(r => r[i]))
            .DistinctBy(p => p.Id, StringComparer.Ordinal)
            .Take(ShelfLength)
            .ToList();
    }

    private static async Task<IReadOnlyList<PlaylistInfo>> SafeAsync(Func<Task<IReadOnlyList<PlaylistInfo>>> load)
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
