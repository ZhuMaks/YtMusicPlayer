using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Views;

namespace YtMusicPlayer.ViewModels;

/// <summary>ViewModel for one playlist / mix / chart: loads its tracks and plays them.</summary>
public sealed partial class PlaylistViewModel : ObservableObject, IQueryAttributable
{
    private readonly PlayerViewModel _player;
    private PlaylistRequest? _request;

    public PlaylistViewModel(PlayerViewModel player)
    {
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

        if (query.TryGetValue(PlaylistPage.PlaylistParameter, out var value) && value is PlaylistRequest request)
        {
            _request = request;
            Title = request.Title;
            ThumbnailUrl = request.ThumbnailUrl;
            LoadCommand.Execute(null);
        }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (_request is null || IsLoading)
        {
            return;
        }

        IsLoading = true;
        StatusText = "Завантажую треки…";
        try
        {
            var tracks = await _request.LoadTracks(CancellationToken.None);

            Tracks.Clear();
            foreach (var track in tracks)
            {
                Tracks.Add(track);
            }

            // Lists without their own cover (Liked videos, genre charts) use the first track's one.
            if (ThumbnailUrl is null && tracks.Count > 0)
            {
                ThumbnailUrl = tracks[0].ThumbnailUrl;
            }

            StatusText = tracks.Count == 0 ? "У плейлисті немає доступних треків." : $"Треків: {tracks.Count}";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StatusText = $"Не вдалося завантажити: {ex.Message}";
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
