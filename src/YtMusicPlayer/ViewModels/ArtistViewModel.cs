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
using YtMusicPlayer.Views;

namespace YtMusicPlayer.ViewModels;

/// <summary>
/// The author page: the channel that uploaded a track, with everything it uploaded and its playlists.
/// </summary>
public sealed partial class ArtistViewModel : ObservableObject, IQueryAttributable
{
    // Enough to scroll through for a long time; the newest uploads come first.
    private const int MaxUploads = 200;
    private const int MaxPlaylists = 12;

    private readonly IChannelService _channels;
    private readonly PlayerViewModel _player;
    private readonly PlaylistOpener _opener;
    private readonly IPlaylistRepository _playlists;
    private readonly IDialogService _dialogs;
    private Track? _track;

    public ArtistViewModel(
        IChannelService channels,
        PlayerViewModel player,
        PlaylistOpener opener,
        IPlaylistRepository playlists,
        IDialogService dialogs)
    {
        _playlists = playlists;
        _dialogs = dialogs;
        _channels = channels;
        _player = player;
        _opener = opener;
        Title = string.Empty;
        StatusText = string.Empty;
    }

    /// <summary>The channel's uploads.</summary>
    public ObservableCollection<Track> Tracks { get; } = [];

    /// <summary>Playlists the channel made.</summary>
    public ObservableCollection<PlaylistInfo> Playlists { get; } = [];

    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial string? AvatarUrl { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; }

    [ObservableProperty]
    public partial bool HasPlaylists { get; set; }

    [ObservableProperty]
    public partial bool HasTracks { get; set; }

    [ObservableProperty]
    public partial Track? SelectedTrack { get; set; }

    [ObservableProperty]
    public partial PlaylistInfo? SelectedPlaylist { get; set; }

    /// <summary>Called by Shell with the navigation parameters (see ShellNavigationService).</summary>
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.TryGetValue(ArtistPage.TrackParameter, out var value) && value is Track track)
        {
            _track = track;
            LoadCommand.Execute(null);
        }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (_track is null || IsLoading)
        {
            return;
        }

        IsLoading = true;
        StatusText = AppResources.Artist_Loading;
        try
        {
            var channel = await _channels.GetChannelOfTrackAsync(_track.Id);
            Title = channel.Title;
            AvatarUrl = channel.AvatarUrl;

            // Both at once; the playlists are a bonus, so their failure does not hide the tracks.
            var playlists = LoadPlaylistsAsync(channel);
            var uploads = await _channels.GetUploadsAsync(channel.Id, MaxUploads);

            Tracks.Clear();
            foreach (var track in uploads)
            {
                Tracks.Add(track);
            }

            HasTracks = Tracks.Count > 0;
            StatusText = HasTracks ? Loc.Format(AppResources.Common_TrackCountFormat, Tracks.Count) : AppResources.Artist_NoTracks;

            Playlists.Clear();
            foreach (var playlist in await playlists)
            {
                Playlists.Add(playlist);
            }

            HasPlaylists = Playlists.Count > 0;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = Loc.Format(AppResources.Artist_LoadErrorFormat, ex.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private Task PlayAllAsync() => Tracks.Count == 0 ? Task.CompletedTask : _player.PlayAsync(Tracks.ToList(), 0);

    [RelayCommand]
    private Task ShufflePlayAsync()
    {
        if (Tracks.Count == 0)
        {
            return Task.CompletedTask;
        }

        _player.EnableShuffle();
        return _player.PlayAsync(Tracks.ToList(), Random.Shared.Next(Tracks.Count));
    }

    /// <summary>Keeps the author's tracks as an own playlist (named after the author, can be changed).</summary>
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
        WeakReferenceMessenger.Default.Send(new PlaylistsChangedMessage());
        _player.ShowInfo(Loc.Format(AppResources.Playlist_SavedFormat, name));
    }

    private async Task<IReadOnlyList<PlaylistInfo>> LoadPlaylistsAsync(ChannelInfo channel)
    {
        try
        {
            return await _channels.GetPlaylistsAsync(channel, MaxPlaylists);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"[Artist] Playlists failed: {ex.Message}");
            return [];
        }
    }

    // A tapped upload plays the uploads from there, like a playlist.
    partial void OnSelectedTrackChanged(Track? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedTrack = null;
        _ = _player.PlayAsync(Tracks.ToList(), Tracks.IndexOf(value));
    }

    partial void OnSelectedPlaylistChanged(PlaylistInfo? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedPlaylist = null;
        _ = _opener.OpenAsync(value);
    }
}
