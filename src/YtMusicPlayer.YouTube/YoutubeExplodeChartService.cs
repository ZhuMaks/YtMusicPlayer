using System.Globalization;
using YoutubeExplode;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube;

/// <summary>
/// Genre charts built from YouTube's own curated "top hits" playlists: searches for the
/// current year's hits playlist of the genre and returns its tracks.
/// </summary>
public sealed class YoutubeExplodeChartService(YoutubeClient client, TimeProvider time) : IChartService
{
    // How many playlist search results to try before giving up (some are empty or tiny).
    private const int PlaylistCandidates = 3;
    private const int MinimumUsefulTracks = 10;

    public async Task<IReadOnlyList<Track>> GetTopTracksAsync(string query, int maxTracks, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxTracks);

        var year = time.GetLocalNow().Year.ToString(CultureInfo.InvariantCulture);
        var best = new List<Track>();
        var tried = 0;

        await foreach (var playlist in client.Search.GetPlaylistsAsync($"top {query} hits {year}", cancellationToken))
        {
            var tracks = new List<Track>(maxTracks);
            await foreach (var video in client.Playlists.GetVideosAsync(playlist.Id, cancellationToken))
            {
                if (VideoMapper.ToTrack(video) is { } track)
                {
                    tracks.Add(track);
                }

                if (tracks.Count >= maxTracks)
                {
                    break;
                }
            }

            if (tracks.Count > best.Count)
            {
                best = tracks;
            }

            if (best.Count >= MinimumUsefulTracks || ++tried >= PlaylistCandidates)
            {
                break;
            }
        }

        return best;
    }
}
