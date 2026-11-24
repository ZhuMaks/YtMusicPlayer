using YoutubeExplode;
using YoutubeExplode.Search;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Metadata;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube;

/// <summary>Searches YouTube for music videos and maps them to <see cref="Track"/>s.</summary>
public sealed class YoutubeExplodeSearchService(YoutubeClient client) : ITrackSearchService
{
    private const int MaxResults = 30;

    // Longer videos are usually mixes, podcasts or full albums, not single tracks.
    private static readonly TimeSpan s_maxTrackLength = TimeSpan.FromMinutes(20);

    public async Task<IReadOnlyList<Track>> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);

        var tracks = new List<Track>(MaxResults);

        // GetVideosAsync pages through results lazily: we stop as soon as we have enough.
        await foreach (var video in client.Search.GetVideosAsync(query, cancellationToken))
        {
            if (ToTrack(video) is { } track)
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

    private static Track? ToTrack(VideoSearchResult video)
    {
        // Live streams have no duration; very long videos are not single tracks.
        if (video.Duration is not { } duration || duration == TimeSpan.Zero || duration > s_maxTrackLength)
        {
            return null;
        }

        var (artist, title) = TrackTitleParser.Parse(video.Title, video.Author.ChannelTitle);
        var thumbnail = video.Thumbnails.OrderByDescending(t => t.Resolution.Area).FirstOrDefault();

        return new Track(video.Id.Value, title, artist, duration, thumbnail?.Url);
    }
}
