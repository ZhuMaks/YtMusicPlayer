using YoutubeExplode;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube;

/// <summary>
/// Radio based on YouTube "Mix" playlists. For every video YouTube offers an auto-generated
/// mix with id "RD" + video id: the same list you get in the "Mix" panel next to a video,
/// built by YouTube's own recommendation system from what people listen to together.
/// </summary>
public sealed class YoutubeExplodeRadioService(YoutubeClient client) : IRadioService
{
    // Mixes of game and film soundtracks often contain videos about the game/film, not music.
    private static readonly string[] s_nonMusicWords =
    [
        "review", "trailer", "gameplay", "walkthrough", "let's play", "lets play", "reaction",
        "explained", "analysis", "teaser", "#shorts", "обзор", "огляд", "прохождение", "проходження",
    ];

    public async Task<IReadOnlyList<Track>> GetRadioAsync(Track seed, int maxTracks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(seed);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxTracks);

        var tracks = new List<Track>(maxTracks);
        await foreach (var video in client.Playlists.GetVideosAsync("RD" + seed.Id, cancellationToken))
        {
            // The mix starts with the seed itself; skip it and anything that is not a track.
            if (video.Id.Value != seed.Id && !LooksLikeNonMusic(video.Title) && VideoMapper.ToTrack(video) is { } track)
            {
                tracks.Add(track);
            }

            if (tracks.Count >= maxTracks)
            {
                break;
            }
        }

        return tracks;
    }

    private static bool LooksLikeNonMusic(string title) =>
        s_nonMusicWords.Any(word => title.Contains(word, StringComparison.OrdinalIgnoreCase));
}
