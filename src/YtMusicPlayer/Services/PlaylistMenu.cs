using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Downloads;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Messages;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Services;

/// <summary>
/// The menu of a playlist or mix card (held on a phone, right-clicked on a PC): play, shuffle,
/// download or keep it without opening it first. Lives in Application.Resources, like TrackMenu.
/// </summary>
public sealed partial class PlaylistMenu
{
    private readonly PlaylistOpener _opener;
    private readonly PlayerViewModel _player;
    private readonly IDialogService _dialogs;
    private readonly DownloadManager _downloads;
    private readonly IPlaylistRepository _playlists;
    private readonly INavigationService _navigation;

    public PlaylistMenu(
        PlaylistOpener opener,
        PlayerViewModel player,
        IDialogService dialogs,
        DownloadManager downloads,
        IPlaylistRepository playlists,
        INavigationService navigation)
    {
        _opener = opener;
        _player = player;
        _dialogs = dialogs;
        _downloads = downloads;
        _playlists = playlists;
        _navigation = navigation;
    }

    /// <param name="item">A <see cref="PlaylistInfo"/> card or a <see cref="MixCard"/>.</param>
    [RelayCommand]
    private async Task ShowAsync(object? item)
    {
        PlaylistRequest? request = item switch
        {
            PlaylistInfo playlist => _opener.CreateRequest(playlist),
            MixCard mix => PlaylistRequest.FromPlaylist(mix.Playlist) with { Title = mix.Title },
            _ => null,
        };
        if (request is null)
        {
            return;
        }

        var isOwn = request.OwnPlaylistId is not null;
        var actions = new List<string>
        {
            AppResources.Menu_Open,
            AppResources.Playlist_Play,
            AppResources.Player_Shuffle,
            AppResources.Download_All,
        };
        if (!isOwn)
        {
            actions.Add(AppResources.Common_SaveAsPlaylist);
        }

        var choice = await _dialogs.ChooseAsync(request.Title, actions.ToArray());
        if (choice is null)
        {
            return;
        }

        if (choice == AppResources.Menu_Open)
        {
            await _navigation.OpenPlaylistAsync(request);
            return;
        }

        // Everything else needs the tracks (a YouTube playlist is read from the network here).
        IReadOnlyList<Track> tracks;
        try
        {
            tracks = await request.LoadTracks(CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _player.ShowInfo(Loc.Format(AppResources.Playlist_LoadErrorFormat, ex.Message));
            return;
        }

        if (tracks.Count == 0)
        {
            return;
        }

        if (choice == AppResources.Playlist_Play)
        {
            await _player.PlayAsync(tracks, 0, request.PlayingId);
        }
        else if (choice == AppResources.Player_Shuffle)
        {
            _player.EnableShuffle();
            await _player.PlayAsync(tracks, Random.Shared.Next(tracks.Count), request.PlayingId);
        }
        else if (choice == AppResources.Download_All)
        {
            var added = _downloads.Enqueue(tracks);
            _player.ShowInfo(added == 0 ? AppResources.Download_AllAlready : Loc.Format(AppResources.Download_QueuedFormat, added));
        }
        else if (choice == AppResources.Common_SaveAsPlaylist)
        {
            var name = await _dialogs.PromptAsync(AppResources.Common_SaveAsPlaylist, AppResources.Common_PlaylistName, request.Title);
            if (name is not null)
            {
                await _playlists.CreateAsync(name, tracks);
                WeakReferenceMessenger.Default.Send(new PlaylistsChangedMessage());
                _player.ShowInfo(Loc.Format(AppResources.Playlist_SavedFormat, name));
            }
        }
    }
}
