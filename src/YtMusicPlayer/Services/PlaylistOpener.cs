using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Services;

/// <summary>Opens any playlist card on the playlist page, wherever its tracks come from.</summary>
/// <remarks>
/// Own playlists are read from the database, the user's YouTube playlists through the YouTube API,
/// and other people's public playlists without an account (no API quota). Home and Search show
/// the same cards, so the choice lives here once instead of in every view model.
/// </remarks>
public sealed class PlaylistOpener
{
    private readonly INavigationService _navigation;
    private readonly IPlaylistRepository _playlists;
    private readonly IPlaylistProvider _youTubePlaylists;
    private readonly IPlaylistSearchService _publicPlaylists;

    public PlaylistOpener(
        INavigationService navigation,
        IPlaylistRepository playlists,
        IPlaylistProvider youTubePlaylists,
        IPlaylistSearchService publicPlaylists)
    {
        _navigation = navigation;
        _playlists = playlists;
        _youTubePlaylists = youTubePlaylists;
        _publicPlaylists = publicPlaylists;
    }

    public Task OpenAsync(PlaylistInfo playlist) => _navigation.OpenPlaylistAsync(CreateRequest(playlist));

    /// <summary>What the playlist page needs: title, cover and how to load the tracks.</summary>
    public PlaylistRequest CreateRequest(PlaylistInfo playlist)
    {
        ArgumentNullException.ThrowIfNull(playlist);

        return playlist.Source switch
        {
            PlaylistSource.Local => new PlaylistRequest(
                playlist.Title,
                playlist.ThumbnailUrl,
                async ct => (await _playlists.GetAsync(playlist.Id, ct))?.Tracks ?? Array.Empty<Track>(),
                OwnPlaylistId: playlist.Id),
            PlaylistSource.Community => new PlaylistRequest(
                playlist.Title,
                playlist.ThumbnailUrl,
                ct => _publicPlaylists.GetTracksAsync(playlist.Id, ct),
                SourceId: playlist.Id),
            _ => new PlaylistRequest(playlist.Title, playlist.ThumbnailUrl, ct => _youTubePlaylists.GetTracksAsync(playlist.Id, ct), SourceId: playlist.Id),
        };
    }
}
