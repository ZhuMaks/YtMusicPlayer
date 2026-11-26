using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Recommendations;

/// <summary>
/// Builds the personal home feed (Daily Mixes, Discover Mix, artist radios) from the local
/// listening history and likes, using radio results as the source of new tracks.
/// </summary>
/// <remarks>
/// How it works:
/// <list type="number">
/// <item>Every known track gets a score: plays in the last 30 days count fully, plays in the
/// last year a quarter, older ones a twentieth; likes add a bonus. Fresh taste wins,
/// old favourites still matter.</item>
/// <item>Scores are summed per artist; the top artists become "taste clusters".</item>
/// <item>Daily Mix N = the user's own tracks of artist N + radio from their best tracks,
/// shuffled with a seed that changes once a day (stable during the day, new tomorrow).</item>
/// <item>Discover Mix = radio from recent likes, keeping only tracks the user has never played.</item>
/// <item>"Because you listened to X" = radio from the latest played tracks (one per artist).</item>
/// <item>New for you = never-played tracks from radios of the second-best tracks of top artists.</item>
/// <item>Artist radio = radio from each top artist's best track.</item>
/// <item>Your top tracks = most played; Forgotten favourites = often played before, but not in
/// the last 30 days; On repeat = most played in the last two weeks.</item>
/// <item>Liked mix = likes + radio from a few of them; time-of-day mix = what the user usually
/// plays at this part of the day (morning, afternoon, evening, night) + similar tracks.</item>
/// </list>
/// </remarks>
public sealed class RecommendationEngine
{
    private const int MaxDailyMixes = 3;
    private const int MaxArtistRadios = 6;
    private const int MaxBecauseYouListened = 4;
    private const int SeedsPerMix = 2;
    private const int MixLength = 40;
    private const int RadioLength = 25;
    private const double LikeBonus = 3;
    private const double YearPlayWeight = 0.25;
    private const double AncientPlayWeight = 0.05;
    private const int NewForYouLength = 24;
    private const int MinLikesForLikedMix = 3;
    private const int MinPlaysForDaypartMix = 5;
    private const int MinTracksForTopMix = 5;
    private const int MinPlaysForFavourite = 3;

    private static readonly TimeSpan s_tasteWindow = TimeSpan.FromDays(30);
    private static readonly TimeSpan s_yearWindow = TimeSpan.FromDays(365);
    private static readonly TimeSpan s_onRepeatWindow = TimeSpan.FromDays(14);
    private static readonly TimeSpan s_daypartWindow = TimeSpan.FromDays(60);

    private readonly ILibraryRepository _library;
    private readonly IRadioService _radio;
    private readonly TimeProvider _time;

    public RecommendationEngine(ILibraryRepository library, IRadioService radio, TimeProvider time)
    {
        _library = library;
        _radio = radio;
        _time = time;
    }

    /// <summary>Builds the feed. Returns an empty list when there is no history or likes yet.</summary>
    public async Task<IReadOnlyList<FeedSection>> BuildHomeFeedAsync(CancellationToken cancellationToken = default)
    {
        var now = _time.GetUtcNow();
        var recent = await _library.GetMostPlayedAsync(now - s_tasteWindow, 200, cancellationToken).ConfigureAwait(false);
        var lastYear = await _library.GetMostPlayedAsync(now - s_yearWindow, 2000, cancellationToken).ConfigureAwait(false);
        var everPlayed = await _library.GetMostPlayedAsync(DateTimeOffset.MinValue, 5000, cancellationToken).ConfigureAwait(false);
        var liked = await _library.GetLikedTracksAsync(cancellationToken).ConfigureAwait(false);

        var scored = ScoreTracks(recent, lastYear, everPlayed, liked);
        if (scored.Count == 0)
        {
            return [];
        }

        var artists = scored
            .GroupBy(t => t.Track.Artist, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Artist: g.First().Track.Artist, Score: g.Sum(t => t.Score), Tracks: g.OrderByDescending(t => t.Score).Select(t => t.Track).ToList()))
            .OrderByDescending(a => a.Score)
            .ToList();

        // Every radio is requested at most once, even if several sections use the same seed.
        var radios = new RadioCache(_radio, RadioLength, cancellationToken);
        var day = DateOnly.FromDateTime(now.UtcDateTime).DayNumber;
        var latest = await _library.GetRecentlyPlayedAsync(20, cancellationToken).ConfigureAwait(false);

        // The sections below are built one after another, but the radios they need are all started
        // here at once: by the time a section asks for its radio, it has usually arrived already.
        // (Requests that fail just return nothing, so nothing has to observe this task.)
        _ = radios.GetManyAsync(artists.Take(MaxDailyMixes).SelectMany(a => a.Tracks.Take(SeedsPerMix))
            .Concat(liked.Take(3))
            .Concat(latest.DistinctBy(t => t.Artist, StringComparer.OrdinalIgnoreCase).Take(MaxBecauseYouListened))
            .Concat(artists.Take(MaxArtistRadios).Select(a => a.Tracks[0])));

        var mixes = new List<Playlist>();
        foreach (var (artist, index) in artists.Take(MaxDailyMixes).Select((a, i) => (a, i)))
        {
            var seeds = artist.Tracks.Take(SeedsPerMix).ToList();
            var radioTracks = await radios.GetManyAsync(seeds).ConfigureAwait(false);

            // Familiar tracks first in the pool, then new ones; the daily shuffle mixes them.
            var pool = Distinct(artist.Tracks.Concat(Interleave(radioTracks))).Take(MixLength).ToList();
            if (pool.Count == 0)
            {
                continue;
            }

            var number = index + 1;
            mixes.Add(new Playlist(
                $"mix:daily:{number}",
                $"Daily Mix {number}",
                DailyShuffle(pool, day, number),
                PlaylistSource.Generated,
                pool[0].ThumbnailUrl));
        }

        var discover = await BuildDiscoverAsync(liked, scored, everPlayed, radios, day).ConfigureAwait(false);
        if (discover is not null)
        {
            mixes.Add(discover);
        }

        mixes.AddRange(BuildHistoryMixes(recent, lastYear, everPlayed));

        var onRepeat = await _library.GetMostPlayedAsync(now - s_onRepeatWindow, MixLength, cancellationToken).ConfigureAwait(false);
        if (BuildOnRepeat(onRepeat) is { } onRepeatMix)
        {
            mixes.Add(onRepeatMix);
        }

        if (await BuildLikedMixAsync(liked, radios, day).ConfigureAwait(false) is { } likedMix)
        {
            mixes.Add(likedMix);
        }

        var daypartPlays = await _library.GetPlaysAsync(now - s_daypartWindow, 3000, cancellationToken).ConfigureAwait(false);
        if (await BuildDaypartMixAsync(daypartPlays, now, radios, day).ConfigureAwait(false) is { } daypartMix)
        {
            mixes.Add(daypartMix);
        }

        var newForYou = await BuildNewForYouAsync(artists.Select(a => a.Tracks).ToList(), everPlayed, liked, radios, day).ConfigureAwait(false);

        var becauseYouListened = new List<Playlist>();
        foreach (var seed in latest.DistinctBy(t => t.Artist, StringComparer.OrdinalIgnoreCase).Take(MaxBecauseYouListened))
        {
            var tracks = await radios.GetAsync(seed).ConfigureAwait(false);
            if (tracks.Count > 0)
            {
                becauseYouListened.Add(new Playlist(
                    $"mix:because:{seed.Id}",
                    seed.Title,
                    Distinct([seed, .. tracks]).ToList(),
                    PlaylistSource.Generated,
                    seed.ThumbnailUrl));
            }
        }

        var artistRadios = new List<Playlist>();
        foreach (var artist in artists.Take(MaxArtistRadios))
        {
            var seed = artist.Tracks[0];
            var tracks = await radios.GetAsync(seed).ConfigureAwait(false);
            if (tracks.Count == 0)
            {
                continue;
            }

            artistRadios.Add(new Playlist(
                $"mix:radio:{seed.Id}",
                $"{artist.Artist} Radio",
                Distinct([seed, .. tracks]).ToList(),
                PlaylistSource.Generated,
                seed.ThumbnailUrl));
        }

        var sections = new List<FeedSection>();
        if (mixes.Count > 0)
        {
            sections.Add(new FeedSection(FeedSectionKind.Mixes, mixes));
        }

        if (newForYou is not null)
        {
            sections.Add(new FeedSection(FeedSectionKind.NewForYou, [newForYou]));
        }

        if (becauseYouListened.Count > 0)
        {
            sections.Add(new FeedSection(FeedSectionKind.BecauseYouListened, becauseYouListened));
        }

        if (artistRadios.Count > 0)
        {
            sections.Add(new FeedSection(FeedSectionKind.ArtistRadios, artistRadios));
        }

        return sections;
    }

    private static List<(Track Track, double Score)> ScoreTracks(
        IReadOnlyList<TrackPlayCount> recent,
        IReadOnlyList<TrackPlayCount> lastYear,
        IReadOnlyList<TrackPlayCount> everPlayed,
        IReadOnlyList<Track> liked)
    {
        var recentCounts = recent.ToDictionary(p => p.Track.Id, p => p.PlayCount, StringComparer.Ordinal);
        var yearCounts = lastYear.ToDictionary(p => p.Track.Id, p => p.PlayCount, StringComparer.Ordinal);
        var scores = new Dictionary<string, (Track Track, double Score)>(StringComparer.Ordinal);

        // The windows overlap (all-time includes last year includes last 30 days),
        // so each play is weighted by the newest window it falls into.
        foreach (var item in everPlayed)
        {
            var inMonth = recentCounts.GetValueOrDefault(item.Track.Id);
            var inYear = yearCounts.GetValueOrDefault(item.Track.Id);
            var score = inMonth
                + ((inYear - inMonth) * YearPlayWeight)
                + ((item.PlayCount - inYear) * AncientPlayWeight);
            scores[item.Track.Id] = (item.Track, score);
        }

        foreach (var item in recent.Where(p => !scores.ContainsKey(p.Track.Id)))
        {
            scores[item.Track.Id] = (item.Track, item.PlayCount);
        }

        foreach (var track in liked)
        {
            scores[track.Id] = scores.TryGetValue(track.Id, out var existing)
                ? (existing.Track, existing.Score + LikeBonus)
                : (track, LikeBonus);
        }

        return [.. scores.Values];
    }

    private static async Task<Playlist?> BuildDiscoverAsync(
        IReadOnlyList<Track> liked,
        List<(Track Track, double Score)> scored,
        IReadOnlyList<TrackPlayCount> everPlayed,
        RadioCache radios,
        int day)
    {
        // Seeds: the newest likes; without likes, the most played tracks.
        var seeds = liked.Count > 0
            ? liked.Take(3).ToList()
            : scored.OrderByDescending(t => t.Score).Take(3).Select(t => t.Track).ToList();

        var known = new HashSet<string>(everPlayed.Select(p => p.Track.Id).Concat(liked.Select(t => t.Id)), StringComparer.Ordinal);
        var fresh = Distinct(Interleave(await radios.GetManyAsync(seeds).ConfigureAwait(false)))
            .Where(t => !known.Contains(t.Id))
            .Take(MixLength)
            .ToList();

        return fresh.Count == 0
            ? null
            : new Playlist("mix:discover", "Discover Mix", DailyShuffle(fresh, day, salt: 100), PlaylistSource.Generated, fresh[0].ThumbnailUrl);
    }

    private static Playlist? BuildOnRepeat(IReadOnlyList<TrackPlayCount> lastTwoWeeks)
    {
        var tracks = lastTwoWeeks.Where(p => p.PlayCount >= 2).Select(p => p.Track).ToList();
        return tracks.Count < MinTracksForTopMix
            ? null
            : new Playlist("mix:onrepeat", "On Repeat", tracks, PlaylistSource.Generated, tracks[0].ThumbnailUrl);
    }

    private static async Task<Playlist?> BuildLikedMixAsync(IReadOnlyList<Track> liked, RadioCache radios, int day)
    {
        if (liked.Count < MinLikesForLikedMix)
        {
            return null;
        }

        // Different likes seed the radio every day, so the mix changes daily.
        var seeds = DailyShuffle([.. liked], day, salt: 300).Take(3).ToList();
        var similar = Interleave(await radios.GetManyAsync(seeds).ConfigureAwait(false));

        // Half familiar likes, half similar tracks.
        var pool = Distinct(liked.Take(MixLength / 2).Concat(similar)).Take(MixLength).ToList();
        return new Playlist("mix:liked", "Liked Mix", DailyShuffle(pool, day, salt: 301), PlaylistSource.Generated, seeds[0].ThumbnailUrl);
    }

    private async Task<Playlist?> BuildDaypartMixAsync(IReadOnlyList<PlayRecord> plays, DateTimeOffset now, RadioCache radios, int day)
    {
        var daypart = DaypartOf(TimeZoneInfo.ConvertTime(now, _time.LocalTimeZone).Hour);
        var inDaypart = plays
            .Where(p => DaypartOf(TimeZoneInfo.ConvertTime(p.PlayedAt, _time.LocalTimeZone).Hour) == daypart)
            .ToList();

        if (inDaypart.Count < MinPlaysForDaypartMix)
        {
            return null;
        }

        // The tracks most played at this time of day, then radio from the top two.
        var favourites = inDaypart
            .GroupBy(p => p.Track.Id, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .Select(g => g.First().Track)
            .ToList();
        var similar = Interleave(await radios.GetManyAsync(favourites.Take(2)).ConfigureAwait(false));

        var pool = Distinct(favourites.Take(MixLength / 2).Concat(similar)).Take(MixLength).ToList();
        return new Playlist($"mix:daypart:{daypart}", $"{daypart} Mix", DailyShuffle(pool, day, salt: 400), PlaylistSource.Generated, favourites[0].ThumbnailUrl);
    }

    // 5-11 morning, 12-17 afternoon, 18-22 evening, 23-4 night.
    private static string DaypartOf(int hour) => hour switch
    {
        >= 5 and < 12 => "Morning",
        >= 12 and < 18 => "Afternoon",
        >= 18 and < 23 => "Evening",
        _ => "Night",
    };

    private static async Task<Playlist?> BuildNewForYouAsync(
        IReadOnlyList<List<Track>> artistTracks,
        IReadOnlyList<TrackPlayCount> everPlayed,
        IReadOnlyList<Track> liked,
        RadioCache radios,
        int day)
    {
        // Second-best tracks give different radios than the ones behind the Daily Mixes.
        var seeds = artistTracks.Take(6).Select(tracks => tracks.Count > 1 ? tracks[1] : tracks[0]).ToList();
        if (seeds.Count == 0)
        {
            return null;
        }

        var known = new HashSet<string>(everPlayed.Select(p => p.Track.Id).Concat(liked.Select(t => t.Id)), StringComparer.Ordinal);
        var fresh = Distinct(Interleave(await radios.GetManyAsync(seeds).ConfigureAwait(false)))
            .Where(t => !known.Contains(t.Id))
            .ToList();

        if (fresh.Count == 0)
        {
            return null;
        }

        var picked = DailyShuffle(fresh, day, salt: 200).Take(NewForYouLength).ToList();
        return new Playlist("mix:new", "New for you", picked, PlaylistSource.Generated, picked[0].ThumbnailUrl);
    }

    // Mixes made only from the user's own history, no network needed.
    private static IEnumerable<Playlist> BuildHistoryMixes(
        IReadOnlyList<TrackPlayCount> recent,
        IReadOnlyList<TrackPlayCount> lastYear,
        IReadOnlyList<TrackPlayCount> everPlayed)
    {
        // "Your top" is about the current taste: last year, or all time if the year is too thin.
        var topSource = lastYear.Count(p => p.PlayCount >= 2) >= MinTracksForTopMix ? lastYear : everPlayed;
        var top = topSource.Where(p => p.PlayCount >= 2).Take(MixLength).Select(p => p.Track).ToList();
        if (top.Count >= MinTracksForTopMix)
        {
            yield return new Playlist("mix:top", "Your Top Tracks", top, PlaylistSource.Generated, top[0].ThumbnailUrl);
        }

        var recentIds = recent.Select(p => p.Track.Id).ToHashSet(StringComparer.Ordinal);
        var forgotten = everPlayed
            .Where(p => p.PlayCount >= MinPlaysForFavourite && !recentIds.Contains(p.Track.Id))
            .Take(MixLength)
            .Select(p => p.Track)
            .ToList();
        if (forgotten.Count >= MinTracksForTopMix)
        {
            yield return new Playlist("mix:forgotten", "Forgotten Favourites", forgotten, PlaylistSource.Generated, forgotten[0].ThumbnailUrl);
        }
    }

    // Takes the 1st track of every list, then the 2nd of every list, ... so no single seed dominates.
    private static IEnumerable<Track> Interleave(IReadOnlyList<IReadOnlyList<Track>> lists)
    {
        var longest = lists.Count == 0 ? 0 : lists.Max(l => l.Count);
        for (var i = 0; i < longest; i++)
        {
            foreach (var list in lists)
            {
                if (i < list.Count)
                {
                    yield return list[i];
                }
            }
        }
    }

    private static IEnumerable<Track> Distinct(IEnumerable<Track> tracks) => tracks.DistinctBy(t => t.Id, StringComparer.Ordinal);

    /// <summary>
    /// Shuffle that is the same all day and different the next day. <see cref="Random"/> created
    /// with a fixed seed always produces the same sequence, so the seed is built from the date.
    /// (Not string.GetHashCode: it is randomized per process, so it would change on every launch.)
    /// </summary>
    private static List<Track> DailyShuffle(List<Track> tracks, int day, int salt)
    {
        var random = new Random(unchecked((day * 397) ^ salt));
        var result = tracks.ToList();
        random.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(result));
        return result;
    }

    /// <summary>Remembers radio requests so the same seed is fetched only once per feed build.</summary>
    private sealed class RadioCache(IRadioService radio, int length, CancellationToken cancellationToken)
    {
        // At most a few radio requests at a time, across all feed builds: dozens at once would only
        // get the app throttled by YouTube. Static, so it lives as long as the app and needs no disposal.
        private static readonly SemaphoreSlim s_parallel = new(6, 6);

        private readonly Dictionary<string, Task<IReadOnlyList<Track>>> _requests = new(StringComparer.Ordinal);

        public Task<IReadOnlyList<Track>> GetAsync(Track seed)
        {
            if (!_requests.TryGetValue(seed.Id, out var request))
            {
                request = LoadAsync(seed);
                _requests[seed.Id] = request;
            }

            return request;
        }

        // Several seeds are fetched in parallel: the feed loads in the time of the slowest one.
        public async Task<IReadOnlyList<IReadOnlyList<Track>>> GetManyAsync(IEnumerable<Track> seeds) =>
            await Task.WhenAll(seeds.Select(GetAsync)).ConfigureAwait(false);

        // One failed radio must not break the whole feed: it just contributes no tracks.
        private async Task<IReadOnlyList<Track>> LoadAsync(Track seed)
        {
            try
            {
                await s_parallel.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    return await radio.GetRadioAsync(seed, length, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    s_parallel.Release();
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return [];
            }
        }
    }
}
