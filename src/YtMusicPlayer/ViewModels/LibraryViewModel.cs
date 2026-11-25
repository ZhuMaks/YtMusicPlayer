using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Services;

namespace YtMusicPlayer.ViewModels;

/// <summary>ViewModel for the library page: own playlists, recently played and liked tracks.</summary>
public sealed partial class LibraryViewModel : ObservableObject, ITrackListHost, IDisposable
{
    private const int RecentCount = 20;

    private readonly ILibraryRepository _library;
    private readonly IPlaylistRepository _playlists;
    private readonly PlayerViewModel _player;
    private readonly TrackMenu _trackMenu;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;

    public LibraryViewModel(
        ILibraryRepository library,
        IPlaylistRepository playlists,
        PlayerViewModel player,
        TrackMenu trackMenu,
        IDialogService dialogs,
        INavigationService navigation)
    {
        _library = library;
        _playlists = playlists;
        _player = player;
        _trackMenu = trackMenu;
        _dialogs = dialogs;
        _navigation = navigation;
        StatusText = string.Empty;

        // Likes, plays and playlist changes happen elsewhere; reload so this page stays current.
        _player.LibraryChanged += OnLibraryChanged;
        _trackMenu.PlaylistsChanged += OnLibraryChanged;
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

    // ITrackListHost: the list on this page is "Liked".
    public string? RemoveActionText => "Прибрати з вподобаних";

    public async Task RemoveAsync(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);
        await _library.SetLikedAsync(track, isLiked: false);
        LikedTracks.Remove(track);
        _player.ShowInfo($"«{track.Title}» прибрано з вподобаних");
    }

    public void Dispose()
    {
        _player.LibraryChanged -= OnLibraryChanged;
        _trackMenu.PlaylistsChanged -= OnLibraryChanged;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            Replace(MyPlaylists, await _playlists.GetPlaylistsAsync());
            Replace(RecentlyPlayed, await _library.GetRecentlyPlayedAsync(RecentCount));
            var liked = await _library.GetLikedTracksAsync();
            Replace(LikedTracks, liked);

            StatusText = liked.Count == 0
                ? "Тут з'являться треки, які ви вподобаєте (♡ у плеєрі)."
                : string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = $"Не вдалося завантажити бібліотеку: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task CreatePlaylistAsync()
    {
        var name = await _dialogs.PromptAsync("Новий плейлист", "Назва плейлиста");
        if (name is null)
        {
            return;
        }

        var id = await _playlists.CreateAsync(name, Array.Empty<Track>());
        await LoadAsync();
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
