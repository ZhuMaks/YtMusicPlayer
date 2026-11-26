using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Messages;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.Services;

namespace YtMusicPlayer.ViewModels;

/// <summary>ViewModel for the library page: own playlists, recently played and liked tracks.</summary>
public sealed partial class LibraryViewModel : ObservableObject, ITrackListHost, IRecipient<PlaylistsChangedMessage>, IDisposable
{
    private const int RecentCount = 20;

    private readonly ILibraryRepository _library;
    private readonly IPlaylistRepository _playlists;
    private readonly PlayerViewModel _player;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;

    public LibraryViewModel(
        ILibraryRepository library,
        IPlaylistRepository playlists,
        PlayerViewModel player,
        IDialogService dialogs,
        INavigationService navigation)
    {
        _library = library;
        _playlists = playlists;
        _player = player;
        _dialogs = dialogs;
        _navigation = navigation;
        StatusText = string.Empty;

        // Likes, plays and playlist changes happen elsewhere; reload so this page stays current.
        _player.LibraryChanged += OnLibraryChanged;
        WeakReferenceMessenger.Default.Register(this);
    }

    public ObservableCollection<PlaylistInfo> MyPlaylists { get; } = [];

    public ObservableCollection<Track> RecentlyPlayed { get; } = [];

    public ObservableCollection<Track> LikedTracks { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string StatusText { get; set; }

    [ObservableProperty]
    public partial Track? SelectedRecentTrack { get; set; }

    [ObservableProperty]
    public partial Track? SelectedLikedTrack { get; set; }

    [ObservableProperty]
    public partial PlaylistInfo? SelectedPlaylist { get; set; }

    public bool HasStatus => StatusText.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoPlaylists))]
    public partial bool HasPlaylists { get; set; }

    public bool HasNoPlaylists => !HasPlaylists;

    [ObservableProperty]
    public partial bool HasRecent { get; set; }

    // ITrackListHost: the list on this page is "Liked".
    public string? RemoveActionText => AppResources.Library_RemoveFromLiked;

    public async Task RemoveAsync(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);
        await _library.SetLikedAsync(track, isLiked: false);
        LikedTracks.Remove(track);
        _player.ShowInfo(Loc.Format(AppResources.Library_RemovedFromLikedFormat, track.Title));
    }

    public void Receive(PlaylistsChangedMessage message) => LoadCommand.Execute(null);

    public void Dispose()
    {
        _player.LibraryChanged -= OnLibraryChanged;
        WeakReferenceMessenger.Default.Unregister<PlaylistsChangedMessage>(this);
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            Replace(MyPlaylists, await _playlists.GetPlaylistsAsync());
            HasPlaylists = MyPlaylists.Count > 0;
            Replace(RecentlyPlayed, await _library.GetRecentlyPlayedAsync(RecentCount));
            HasRecent = RecentlyPlayed.Count > 0;
            var liked = await _library.GetLikedTracksAsync();
            Replace(LikedTracks, liked);

            StatusText = liked.Count == 0
                ? AppResources.Library_LikedEmpty
                : string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = Loc.Format(AppResources.Library_LoadErrorFormat, ex.Message);
        }
    }

    [RelayCommand]
    private Task OpenDownloadsAsync() => _navigation.OpenDownloadsAsync();

    [RelayCommand]
    private Task OpenHistoryAsync() => _navigation.OpenHistoryAsync();

    [RelayCommand]
    private async Task CreatePlaylistAsync()
    {
        var name = await _dialogs.PromptAsync(AppResources.Common_NewPlaylist, AppResources.Common_PlaylistName);
        if (name is null)
        {
            return;
        }

        var id = await _playlists.CreateAsync(name, Array.Empty<Track>());
        WeakReferenceMessenger.Default.Send(new PlaylistsChangedMessage());
        await OpenPlaylistAsync(new PlaylistInfo(id, name, 0, null, PlaylistSource.Local));
    }

    partial void OnSelectedPlaylistChanged(PlaylistInfo? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedPlaylist = null;
        _ = OpenPlaylistAsync(value);
    }

    partial void OnSelectedRecentTrackChanged(Track? value)
    {
        if (value is null)
        {
            return;
        }

        _ = _player.PlayAsync(RecentlyPlayed.ToList(), RecentlyPlayed.IndexOf(value));
        SelectedRecentTrack = null;
    }

    partial void OnSelectedLikedTrackChanged(Track? value)
    {
        if (value is null)
        {
            return;
        }

        _ = _player.PlayAsync(LikedTracks.ToList(), LikedTracks.IndexOf(value));
        SelectedLikedTrack = null;
    }

    private Task OpenPlaylistAsync(PlaylistInfo playlist) =>
        _navigation.OpenPlaylistAsync(new PlaylistRequest(
            playlist.Title,
            playlist.ThumbnailUrl,
            async ct => (await _playlists.GetAsync(playlist.Id, ct))?.Tracks ?? [],
            OwnPlaylistId: playlist.Id));

    private static void Replace<T>(ObservableCollection<T> target, IReadOnlyList<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }

    private void OnLibraryChanged(object? sender, EventArgs e) => LoadCommand.Execute(null);
}
