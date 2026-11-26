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
/// The "..." menu of a track, the same in every list. One instance lives in Application.Resources,
/// so the shared row template can bind to it from any page.
/// </summary>
public sealed partial class TrackMenu
{

    private readonly PlayerViewModel _player;
    private readonly IPlaylistRepository _playlists;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly DownloadManager _downloads;

    public TrackMenu(
        PlayerViewModel player,
        IPlaylistRepository playlists,
        IDialogService dialogs,
        INavigationService navigation,
        DownloadManager downloads)
    {
        _downloads = downloads;
        _navigation = navigation;
        _player = player;
        _playlists = playlists;
        _dialogs = dialogs;
    }

    [RelayCommand]
    private async Task ShowAsync(Track? track)
    {
        // Now playing passes its current track, which is null for a moment between tracks.
        if (track is null)
        {
            return;
        }

        // The page that is on screen decides whether (and how) a track can be taken out of its list.
        var host = Shell.Current?.CurrentPage?.BindingContext as ITrackListHost;

        // Texts are read now (not kept in constants), so the menu follows the current language.
        // Explicit array rather than a collection expression typed as an interface: the Windows
        // interop generator needs concrete types to stay trimming-safe (CsWinRT1032).
        var downloadState = _downloads.GetState(track.Id);
        var actions = new List<string>
        {
            AppResources.Menu_PlayNext,
            AppResources.Menu_AddToQueue,
            AppResources.Menu_AddToPlaylist,
            AppResources.Player_RadioFromTrack,
            AppResources.Menu_GoToAuthor,
            DownloadActionText(downloadState),
        };
        if (downloadState == DownloadState.Downloaded)
        {
            actions.Add(AppResources.Export_ToMusic);
        }

        var choice = await _dialogs.ChooseAsync(track.Title, actions.ToArray(), host?.RemoveActionText);
        if (choice is null)
        {
            return;
        }

        if (choice == AppResources.Menu_PlayNext)
        {
            _player.PlayNext(track);
        }
        else if (choice == AppResources.Menu_AddToQueue)
        {
            _player.AddToQueue(track);
        }
        else if (choice == AppResources.Menu_AddToPlaylist)
        {
            await AddToPlaylistAsync(track);
        }
        else if (choice == AppResources.Player_RadioFromTrack)
        {
            await _player.StartRadioAsync(track);
        }
        else if (choice == AppResources.Menu_GoToAuthor)
        {
            await _navigation.OpenArtistAsync(track);
        }
        else if (choice == AppResources.Menu_Download)
        {
            _downloads.Enqueue(new[] { track });
            _player.ShowInfo(Loc.Format(AppResources.Download_StartedFormat, track.Title));
        }
        else if (choice == AppResources.Menu_CancelDownload || choice == AppResources.Menu_RemoveDownload)
        {
            await _downloads.RemoveAsync(track.Id);
        }
        else if (choice == AppResources.Export_ToMusic)
        {
            await ExportAsync(track);
        }
        else if (host is not null && choice == host.RemoveActionText)
        {
            await host.RemoveAsync(track);
        }
    }

    private async Task ExportAsync(Track track)
    {
        var download = _downloads.GetDownloaded().FirstOrDefault(d => d.Track.Id == track.Id);
        if (download is null)
        {
            return;
        }

        try
        {
            var copied = await MusicFolderExporter.ExportAsync(new[] { download });
            _player.ShowInfo(copied == 0
                ? AppResources.Export_AllThere
                : Loc.Format(AppResources.Export_DoneFormat, copied, MusicFolderExporter.LocationText));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _player.ShowInfo(Loc.Format(AppResources.Export_FailedFormat, ex.Message));
        }
    }

    // One item that follows the track's state: download it, stop downloading it, or delete it.
    private static string DownloadActionText(DownloadState state) => state switch
    {
        DownloadState.Queued or DownloadState.Downloading => AppResources.Menu_CancelDownload,
        DownloadState.Downloaded => AppResources.Menu_RemoveDownload,
        _ => AppResources.Menu_Download,
    };

    private async Task AddToPlaylistAsync(Track track)
    {
        var own = await _playlists.GetPlaylistsAsync();
        var newPlaylist = AppResources.Menu_NewPlaylistOption;
        var choice = await _dialogs.ChooseAsync(AppResources.Menu_AddToPlaylistTitle, own.Select(p => p.Title).Prepend(newPlaylist).ToArray());
        if (choice is null)
        {
            return;
        }

        if (choice == newPlaylist)
        {
            var name = await _dialogs.PromptAsync(AppResources.Common_NewPlaylist, AppResources.Common_PlaylistName);
            if (name is null)
            {
                return;
            }

            await _playlists.CreateAsync(name, new[] { track });
            _player.ShowInfo(Loc.Format(AppResources.Menu_PlaylistCreatedFormat, name));
        }
        else
        {
            var playlist = own.First(p => p.Title == choice);
            var added = await _playlists.AddTracksAsync(playlist.Id, new[] { track });
            _player.ShowInfo(Loc.Format(added > 0 ? AppResources.Menu_AddedToFormat : AppResources.Menu_AlreadyInFormat, playlist.Title));
        }

        WeakReferenceMessenger.Default.Send(new PlaylistsChangedMessage());
    }
}
