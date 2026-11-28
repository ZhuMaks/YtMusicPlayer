using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Collections;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Downloads;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Messages;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.Services;
using YtMusicPlayer.Views;

namespace YtMusicPlayer.ViewModels;

/// <summary>
/// ViewModel for one list of tracks: an own playlist (editable: reorder, remove, rename, delete)
/// or a mix / chart / YouTube playlist (read-only: hide tracks for now, save as own playlist).
/// </summary>
public sealed partial class PlaylistViewModel : ObservableObject, IQueryAttributable, ITrackListHost
{
    private readonly PlayerViewModel _player;
    private readonly ViewCounts _viewCounts;
    private readonly IPlaylistRepository _playlists;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly DownloadManager _downloads;
    private PlaylistRequest? _request;

    public PlaylistViewModel(
        PlayerViewModel player,
        IPlaylistRepository playlists,
        IDialogService dialogs,
        INavigationService navigation,
        DownloadManager downloads,
        ViewCounts viewCounts)
    {
        _viewCounts = viewCounts;
        _downloads = downloads;
        _player = player;
        _playlists = playlists;
        _dialogs = dialogs;
        _navigation = navigation;
        Title = string.Empty;
        StatusText = string.Empty;
    }

    public BulkObservableCollection<Track> Tracks { get; } = [];

    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial string? ThumbnailUrl { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; }

    [ObservableProperty]
    public partial Track? SelectedTrack { get; set; }

    /// <summary>True for the user's own playlists: tracks can be reordered and removed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReadOnlyList), nameof(KindText), nameof(RemoveActionText))]
    public partial bool IsOwnPlaylist { get; set; }

    public bool IsReadOnlyList => !IsOwnPlaylist;

    public string KindText => IsOwnPlaylist ? AppResources.Playlist_KindOwn : AppResources.Playlist_Kind;

    // ITrackListHost: what "remove" means in this list.
    public string? RemoveActionText => IsOwnPlaylist ? AppResources.Playlist_RemoveFromPlaylist : AppResources.Playlist_HideHere;

    /// <summary>Called by Shell with the navigation parameters (see ShellNavigationService).</summary>
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.TryGetValue(PlaylistPage.PlaylistParameter, out var value) && value is PlaylistRequest request)
        {
            _request = request;
            Title = request.Title;
            ThumbnailUrl = request.ThumbnailUrl;
            IsOwnPlaylist = request.OwnPlaylistId is not null;
            OnPropertyChanged(nameof(SourceId));
            LoadCommand.Execute(null);
        }
    }

    public async Task RemoveAsync(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);

        if (_request?.OwnPlaylistId is { } playlistId)
        {
            await _playlists.RemoveTrackAsync(playlistId, track.Id);
            NotifyPlaylistsChanged();
            _player.ShowInfo(Loc.Format(AppResources.Playlist_RemovedFormat, track.Title));
        }
        else
        {
            // "Not now, not here": gone from this list and from the queue, nothing is stored.
            _player.RemoveFromQueue(track.Id);
            _player.ShowInfo(Loc.Format(AppResources.Playlist_HiddenFormat, track.Title));
        }

        Tracks.Remove(track);
        UpdateStatus();
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (_request is null || IsLoading)
        {
            return;
        }

        IsLoading = true;
        StatusText = AppResources.Playlist_Loading;
        try
        {
            var tracks = await _request.LoadTracks(CancellationToken.None);

            Tracks.ReplaceAll(tracks);
            _viewCounts.Prefetch(tracks.Select(t => t.Id));

            // Lists without their own cover (Liked videos, genre charts) use the first track's one.
            if (ThumbnailUrl is null && tracks.Count > 0)
            {
                ThumbnailUrl = tracks[0].ThumbnailUrl;
            }

            UpdateStatus();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = Loc.Format(AppResources.Playlist_LoadErrorFormat, ex.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private Task PlayAllAsync()
    {
        if (Tracks.Count == 0)
        {
            return Task.CompletedTask;
        }

        // This list is already playing: the button is play / pause for it, not "start over".
        if (SourceId is { } id && _player.CurrentSourceId == id && _player.CurrentTrack is not null)
        {
            return _player.TogglePlayPauseCommand.ExecuteAsync(null);
        }

        return _player.PlayAsync(Tracks.ToList(), 0, SourceId);
    }

    /// <summary>The id this list plays under (see <see cref="PlayerViewModel.CurrentSourceId"/>).</summary>
    public string? SourceId => _request?.PlayingId;

    [RelayCommand]
    private Task ShufflePlayAsync()
    {
        if (Tracks.Count == 0)
        {
            return Task.CompletedTask;
        }

        _player.EnableShuffle();
        return _player.PlayAsync(Tracks.ToList(), Random.Shared.Next(Tracks.Count), SourceId);
    }

    /// <summary>Downloads every track of the list that is not on the device yet.</summary>
    [RelayCommand]
    private void DownloadAll()
    {
        if (Tracks.Count == 0)
        {
            return;
        }

        var added = _downloads.Enqueue(Tracks.ToList());
        _player.ShowInfo(added == 0
            ? AppResources.Download_AllAlready
            : Loc.Format(AppResources.Download_QueuedFormat, added));
    }

    /// <summary>Saves a mix / chart / YouTube list as an own playlist, exactly as it is now.</summary>
    [RelayCommand]
    private async Task SaveAsPlaylistAsync()
    {
        if (Tracks.Count == 0)
        {
            return;
        }

        var name = await _dialogs.PromptAsync(AppResources.Common_SaveAsPlaylist, AppResources.Common_PlaylistName, Title);
        if (name is null)
        {
            return;
        }

        await _playlists.CreateAsync(name, Tracks.ToList());
        NotifyPlaylistsChanged();
        _player.ShowInfo(Loc.Format(AppResources.Playlist_SavedFormat, name));
    }

    // Phone: rename and delete live in a "..." menu, so the header keeps one row of buttons.
    [RelayCommand]
    private async Task ShowMenuAsync()
    {
        var choice = await _dialogs.ChooseAsync(Title, new[] { AppResources.Playlist_Rename }, destructive: AppResources.Playlist_Delete);
        if (choice == AppResources.Playlist_Rename)
        {
            await RenameAsync();
        }
        else if (choice == AppResources.Playlist_Delete)
        {
            await DeleteAsync();
        }
    }

    [RelayCommand]
    private async Task RenameAsync()
    {
        if (_request?.OwnPlaylistId is not { } playlistId)
        {
            return;
        }

        var name = await _dialogs.PromptAsync(AppResources.Playlist_RenameTitle, AppResources.Playlist_NewName, Title);
        if (name is null)
        {
            return;
        }

        await _playlists.RenameAsync(playlistId, name);
        Title = name;
        NotifyPlaylistsChanged();
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (_request?.OwnPlaylistId is not { } playlistId
            || !await _dialogs.ConfirmAsync(
                AppResources.Playlist_DeleteTitle,
                Loc.Format(AppResources.Playlist_DeleteMessageFormat, Title),
                AppResources.Playlist_Delete))
        {
            return;
        }

        await _playlists.DeleteAsync(playlistId);
        NotifyPlaylistsChanged();
        await _navigation.GoBackAsync();
    }

    /// <summary>Stores the order after the user dragged a track (called by the page).</summary>
    [RelayCommand]
    private async Task SaveOrderAsync()
    {
        if (_request?.OwnPlaylistId is { } playlistId)
        {
            await _playlists.ReorderAsync(playlistId, Tracks.Select(t => t.Id).ToList());
            NotifyPlaylistsChanged(); // the cover is the first track's one
        }
    }

    // The sidebar and the library show the playlists too; they refresh when told.
    private static void NotifyPlaylistsChanged() => WeakReferenceMessenger.Default.Send(new PlaylistsChangedMessage());

    partial void OnSelectedTrackChanged(Track? value)
    {
        if (value is null)
        {
            return;
        }

        _ = _player.PlayAsync(Tracks.ToList(), Tracks.IndexOf(value), SourceId);
        SelectedTrack = null;
    }

    private void UpdateStatus() =>
        StatusText = Tracks.Count == 0 ? AppResources.Playlist_Empty : Loc.Format(AppResources.Common_TrackCountFormat, Tracks.Count);
}
