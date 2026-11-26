using YoutubeExplode;
using YoutubeExplode.Common;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube;

/// <summary>Public YouTube playlists through YoutubeExplode: no account and no API quota needed.</summary>
public sealed class YoutubeExplodePlaylistSearchService(YoutubeClient client) : IPlaylistSearchService
{
    // Huge playlists (thousands of videos) would take long to read; this many is plenty to listen to.
    private const int MaxTracks = 300;

    public async Task<IReadOnlyList<PlaylistInfo>> SearchPlaylistsAsync(string query, int maxResults, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);

        var playlists = new List<PlaylistInfo>(maxResults);
        await foreach (var result in client.Search.GetPlaylistsAsync(query, cancellationToken))
        {
            playlists.Add(new PlaylistInfo(
                result.Id.Value,
                result.Title,
                TrackCount: null,
                result.Thumbnails.TryGetWithHighestResolution()?.Url,
                PlaylistSource.Community,
                result.Author?.ChannelTitle));

            if (playlists.Count >= maxResults)
            {
                break;
            }
        }

        return playlists;
    }

    public async Task<IReadOnlyList<Track>> GetTracksAsync(string playlistId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playlistId);

        var tracks = new List<Track>();
        await foreach (var video in client.Playlists.GetVideosAsync(playlistId, cancellationToken))
        {
            // Live streams and hour-long videos are left out, as everywhere else.
            if (VideoMapper.ToTrack(video) is { } track)
            {
                tracks.Add(track);
            }

            if (tracks.Count >= MaxTracks)
            {
                break;
            }
        }

        return tracks;
    }
}
