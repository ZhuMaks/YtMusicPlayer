using YoutubeExplode;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube;

/// <summary>Searches YouTube for music videos and maps them to <see cref="Track"/>s.</summary>
public sealed class YoutubeExplodeSearchService(YoutubeClient client) : ITrackSearchService
{
    private const int MaxResults = 30;

    public async Task<IReadOnlyList<Track>> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);

        var tracks = new List<Track>(MaxResults);

        // GetVideosAsync pages through results lazily: we stop as soon as we have enough.
        await foreach (var video in client.Search.GetVideosAsync(query, cancellationToken))
        {
            if (VideoMapper.ToTrack(video) is { } track)
            {
                tracks.Add(track);
            }

            if (tracks.Count >= MaxResults)
            {
                break;
            }
        }

        return tracks;
    }
}
