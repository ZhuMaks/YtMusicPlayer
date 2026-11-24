using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Views;

namespace YtMusicPlayer.ViewModels;

/// <summary>ViewModel for one playlist: loads its tracks and plays them.</summary>
public sealed partial class PlaylistViewModel : ObservableObject, IQueryAttributable
{
    private readonly IPlaylistProvider _provider;
    private readonly PlayerViewModel _player;
    private PlaylistInfo? _playlist;

    public PlaylistViewModel(IPlaylistProvider provider, PlayerViewModel player)
    {
        _provider = provider;
        _player = player;
        Title = string.Empty;
        StatusText = string.Empty;
    }

    public ObservableCollection<Track> Tracks { get; } = [];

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

    /// <summary>Called by Shell with the navigation parameters (see ShellNavigationService).</summary>
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (!query.TryGetValue(PlaylistPage.PlaylistParameter, out var value))
        {
            return;
        }

        switch (value)
        {
            // A YouTube playlist: only the description is known, tracks are loaded now.
            case PlaylistInfo info:
                _playlist = info;
                Title = info.Title;
                ThumbnailUrl = info.ThumbnailUrl;
                LoadCommand.Execute(null);
                break;

            // A generated mix: the tracks come with it.
            case Playlist playlist:
                _playlist = null;
                Title = playlist.Title;
                ThumbnailUrl = playlist.ThumbnailUrl;
                ShowTracks(playlist.Tracks);
                break;
        }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (_playlist is null || IsLoading)
        {
            return;
        }

        IsLoading = true;
        StatusText = "Завантажую треки…";
        try
        {
            ShowTracks(await _provider.GetTracksAsync(_playlist.Id));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = $"Не вдалося завантажити плейлист: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ShowTracks(IReadOnlyList<Track> tracks)
    {
        Tracks.Clear();
        foreach (var track in tracks)
        {
            Tracks.Add(track);
        }

        // The playlist list has no cover for "Liked videos": use the first track's one.
        if (ThumbnailUrl is null && tracks.Count > 0)
        {
            ThumbnailUrl = tracks[0].ThumbnailUrl;
        }

        StatusText = tracks.Count == 0 ? "У плейлисті немає доступних треків." : $"Треків: {tracks.Count}";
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

    partial void OnSelectedTrackChanged(Track? value)
    {
        if (value is null)
        {
            return;
        }

        _ = _player.PlayAsync(Tracks.ToList(), Tracks.IndexOf(value));
        SelectedTrack = null;
    }
}
