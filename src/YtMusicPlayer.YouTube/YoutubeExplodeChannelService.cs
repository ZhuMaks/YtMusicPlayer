using System.Collections.Concurrent;
using YoutubeExplode;
using YoutubeExplode.Common;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube;

/// <summary>Channel data through YoutubeExplode (no account, no API quota).</summary>
/// <remarks>
/// A track only stores the artist name parsed from its title ("Nightcore - Song" gives "Nightcore"),
/// not the channel that uploaded it, so the channel is looked up from the video when the page opens.
/// YouTube has no "playlists of this channel" request that works without the API, so the playlists
/// are found by searching for the channel's name and keeping those it made.
/// </remarks>
public sealed class YoutubeExplodeChannelService(YoutubeClient client) : IChannelService
{
    // How many playlist search results to look through for the channel's own ones.
    private const int PlaylistSearchDepth = 80;

    private readonly ConcurrentDictionary<string, ChannelInfo> _channelOfTrack = new(StringComparer.Ordinal);

    public async Task<ChannelInfo> GetChannelOfTrackAsync(string trackId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);

        if (_channelOfTrack.TryGetValue(trackId, out var known))
        {
            return known;
        }

        var video = await client.Videos.GetAsync(trackId, cancellationToken).ConfigureAwait(false);
        var channel = await client.Channels.GetAsync(video.Author.ChannelId, cancellationToken).ConfigureAwait(false);

        var info = new ChannelInfo(channel.Id.Value, channel.Title, AbsoluteUrl(channel.Thumbnails.TryGetWithHighestResolution()?.Url));
        _channelOfTrack[trackId] = info;
        return info;
    }

    public async Task<IReadOnlyList<Track>> GetUploadsAsync(string channelId, int maxTracks, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channelId);

        var tracks = new List<Track>(maxTracks);
        await foreach (var video in client.Channels.GetUploadsAsync(channelId, cancellationToken))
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

        return tracks;
    }

    public async Task<IReadOnlyList<PlaylistInfo>> GetPlaylistsAsync(ChannelInfo channel, int maxPlaylists, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);

        var playlists = new List<PlaylistInfo>(maxPlaylists);
        var seen = 0;
        await foreach (var result in client.Search.GetPlaylistsAsync(channel.Title, cancellationToken))
        {
            if (result.Author?.ChannelId.Value == channel.Id)
            {
                playlists.Add(new PlaylistInfo(
                    result.Id.Value,
                    result.Title,
                    TrackCount: null,
                    result.Thumbnails.TryGetWithHighestResolution()?.Url,
                    PlaylistSource.Community,
                    channel.Title));
            }

            if (playlists.Count >= maxPlaylists || ++seen >= PlaylistSearchDepth)
            {
                break;
            }
        }

        return playlists;
    }

    // Channel pictures sometimes come without the scheme ("//yt3.ggpht.com/...").
    private static string? AbsoluteUrl(string? url) =>
        url is not null && url.StartsWith("//", StringComparison.Ordinal) ? "https:" + url : url;
}
