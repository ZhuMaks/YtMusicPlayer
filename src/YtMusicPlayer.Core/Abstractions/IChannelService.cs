using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>The author page: the channel that uploaded a track, its uploads and its playlists.</summary>
public interface IChannelService
{
    /// <summary>The channel that uploaded the track with this id.</summary>
    Task<ChannelInfo> GetChannelOfTrackAsync(string trackId, CancellationToken cancellationToken = default);

    /// <summary>The channel's uploads, newest first (live streams and hour-long videos left out).</summary>
    Task<IReadOnlyList<Track>> GetUploadsAsync(string channelId, int maxTracks, CancellationToken cancellationToken = default);

    /// <summary>Public playlists made by the channel.</summary>
    Task<IReadOnlyList<PlaylistInfo>> GetPlaylistsAsync(ChannelInfo channel, int maxPlaylists, CancellationToken cancellationToken = default);
}
