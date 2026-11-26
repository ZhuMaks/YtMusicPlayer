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
/// The channel's playlists come from its "Playlists" tab (<see cref="ChannelPlaylistsPage"/>);
/// if that page cannot be read, from a playlist search for the channel's name, keeping those it made.
/// </remarks>
public sealed class YoutubeExplodeChannelService(YoutubeClient client, HttpClient http) : IChannelService
{
    // Without this cookie YouTube may answer from Europe with its cookie consent page instead.
    private const string ConsentCookie = "SOCS=CAISEwgDEgk0ODE3Nzk3MjQaAmVuIAEaBgiA_LyaBg";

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

        try
        {
            var fromTab = await ReadPlaylistsTabAsync(channel, cancellationToken).ConfigureAwait(false);
            if (fromTab.Count > 0)
            {
                return fromTab.Take(maxPlaylists).ToList();
            }
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            System.Diagnostics.Debug.WriteLine($"[Channel] Playlists tab failed, searching instead: {ex.Message}");
        }

        return await SearchOwnPlaylistsAsync(channel, maxPlaylists, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<PlaylistInfo>> ReadPlaylistsTabAsync(ChannelInfo channel, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://www.youtube.com/channel/{Uri.EscapeDataString(channel.Id)}/playlists");
        request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36");
        request.Headers.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
        request.Headers.TryAddWithoutValidation("Cookie", ConsentCookie);

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return ChannelPlaylistsPage.Parse(html, channel.Title);
    }

    private async Task<IReadOnlyList<PlaylistInfo>> SearchOwnPlaylistsAsync(ChannelInfo channel, int maxPlaylists, CancellationToken cancellationToken)
    {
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
