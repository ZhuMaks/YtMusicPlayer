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

namespace YtMusicPlayer.ViewModels;

/// <summary>ViewModel for the library page: own playlists, recently played and liked tracks.</summary>
public sealed partial class LibraryViewModel : ObservableObject, ITrackListHost, IRecipient<PlaylistsChangedMessage>, IDisposable
{
    private const int RecentCount = 20;

    /// <summary>The id the liked tracks play under (see <see cref="PlayerViewModel.CurrentSourceId"/>).</summary>
    public const string LikedSourceId = "liked";

    private readonly ILibraryRepository _library;
    private readonly ViewCounts _viewCounts;
    private readonly IPlaylistRepository _playlists;
    private readonly PlayerViewModel _player;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;
    private readonly DownloadManager _downloads;

    public LibraryViewModel(
        ILibraryRepository library,
        IPlaylistRepository playlists,
        PlayerViewModel player,
        IDialogService dialogs,
        INavigationService navigation,
        DownloadManager downloads,
        ViewCounts viewCounts)
    {
        _viewCounts = viewCounts;
        _downloads = downloads;
        _library = library;
        _playlists = playlists;
        _player = player;
        _dialogs = dialogs;
        _navigation = navigation;
        StatusText = string.Empty;

        // Likes, plays and playlist changes happen elsewhere; reload so this page stays current.
        _player.LibraryChanged += OnLibraryChanged;
        _downloads.Changed += OnDownloadsChanged;
        WeakReferenceMessenger.Default.Register(this);
        DownloadsSubtitle = DownloadsText();
        LikedSubtitle = string.Empty;
    }

    /// <summary>Under "Liked" on its tile: how many tracks.</summary>
    [ObservableProperty]
    public partial string LikedSubtitle { get; set; }

    /// <summary>Under "Downloads" on its tile: how many tracks are on the device.</summary>
    [ObservableProperty]
    public partial string DownloadsSubtitle { get; set; }

    public BulkObservableCollection<PlaylistInfo> MyPlaylists { get; } = [];

    public BulkObservableCollection<Track> RecentlyPlayed { get; } = [];

    public BulkObservableCollection<Track> LikedTracks { get; } = [];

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
        _downloads.Changed -= OnDownloadsChanged;
        WeakReferenceMessenger.Default.Unregister<PlaylistsChangedMessage>(this);
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            // Worker thread: SQLite runs its "async" queries synchronously, and on the UI thread they
            // made opening the tab stutter. All three together, then the lists change in one go each
            // (and not at all when nothing changed since the last visit).
            var (playlists, recent, liked) = await Task.Run(async () => (
                await _playlists.GetPlaylistsAsync(),
                await _library.GetRecentlyPlayedAsync(RecentCount),
                await _library.GetLikedTracksAsync()));
            Replace(MyPlaylists, playlists);
            HasPlaylists = MyPlaylists.Count > 0;
            Replace(RecentlyPlayed, recent);
            HasRecent = RecentlyPlayed.Count > 0;
            Replace(LikedTracks, liked);
            _viewCounts.Prefetch(liked.Concat(recent).Select(t => t.Id));
            LikedSubtitle = Loc.Format(AppResources.Common_TrackCountFormat, liked.Count);
            DownloadsSubtitle = DownloadsText();

            StatusText = liked.Count == 0
                ? AppResources.Library_LikedEmpty
                : string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = Loc.Format(AppResources.Library_LoadErrorFormat, ex.Message);
        }
    }

    /// <summary>The "Liked" tile: all liked tracks, shuffled.</summary>
    [RelayCommand]
    private Task ShuffleLikedAsync()
    {
        if (LikedTracks.Count == 0)
        {
            _player.ShowInfo(AppResources.Library_LikedEmpty);
            return Task.CompletedTask;
        }

        _player.EnableShuffle();
        return _player.PlayAsync(LikedTracks.ToList(), Random.Shared.Next(LikedTracks.Count), LikedSourceId);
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

        _ = _player.PlayAsync(LikedTracks.ToList(), LikedTracks.IndexOf(value), LikedSourceId);
        SelectedLikedTrack = null;
    }

    private Task OpenPlaylistAsync(PlaylistInfo playlist) =>
        _navigation.OpenPlaylistAsync(new PlaylistRequest(
            playlist.Title,
            playlist.ThumbnailUrl,
            async ct => (await _playlists.GetAsync(playlist.Id, ct))?.Tracks ?? [],
            OwnPlaylistId: playlist.Id));

    private static void Replace<T>(BulkObservableCollection<T> target, IReadOnlyList<T> items) => target.ReplaceAll(items);

    private void OnLibraryChanged(object? sender, EventArgs e) => LoadCommand.Execute(null);

    // Downloads finish on background threads; the tile text is changed on the UI thread.
    // Progress reports are skipped: only a finished or removed download changes the count.
    private void OnDownloadsChanged(object? sender, DownloadChangedEventArgs e)
    {
        if (e.TrackId is null || e.State is DownloadState.Downloaded or DownloadState.None)
        {
            MainThread.BeginInvokeOnMainThread(() => DownloadsSubtitle = DownloadsText());
        }
    }

    private string DownloadsText() => Loc.Format(AppResources.Common_TrackCountFormat, _downloads.GetDownloaded().Count);
}
