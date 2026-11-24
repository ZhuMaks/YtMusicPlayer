using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.ViewModels;

/// <summary>ViewModel for the library page: recently played and liked tracks.</summary>
public sealed partial class LibraryViewModel : ObservableObject, IDisposable
{
    private const int RecentCount = 20;

    private readonly ILibraryRepository _library;
    private readonly PlayerViewModel _player;

    public LibraryViewModel(ILibraryRepository library, PlayerViewModel player)
    {
        _library = library;
        _player = player;
        StatusText = string.Empty;

        // Likes and plays happen in the player bar; reload so this page stays current.
        _player.LibraryChanged += OnLibraryChanged;
    }

    public ObservableCollection<Track> RecentlyPlayed { get; } = [];

    public ObservableCollection<Track> LikedTracks { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string StatusText { get; set; }

    [ObservableProperty]
    public partial Track? SelectedRecentTrack { get; set; }

    [ObservableProperty]
    public partial Track? SelectedLikedTrack { get; set; }

    public bool HasStatus => StatusText.Length > 0;

    public void Dispose() => _player.LibraryChanged -= OnLibraryChanged;

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var recent = await _library.GetRecentlyPlayedAsync(RecentCount);
            var liked = await _library.GetLikedTracksAsync();

            Replace(RecentlyPlayed, recent);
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

    private static void Replace(ObservableCollection<Track> target, IReadOnlyList<Track> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }

    private void OnLibraryChanged(object? sender, EventArgs e) => LoadCommand.Execute(null);
}
