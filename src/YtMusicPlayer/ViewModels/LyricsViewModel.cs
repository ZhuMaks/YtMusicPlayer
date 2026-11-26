using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Lyrics;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Resources.Strings;

namespace YtMusicPlayer.ViewModels;

/// <summary>One line on the lyrics page; only the line being sung is bright (for synced lyrics).</summary>
public sealed partial class LyricLineItem : ObservableObject
{
    private readonly bool _isSynced;

    public LyricLineItem(LyricLine line, bool isSynced)
    {
        Line = line;
        _isSynced = isSynced;
    }

    public LyricLine Line { get; }

    public string Text => Line.Text;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBright))]
    public partial bool IsCurrent { get; set; }

    /// <summary>Unsynced lyrics are all bright: there is no "current line".</summary>
    public bool IsBright => !_isSynced || IsCurrent;
}

/// <summary>Lyrics of the playing track; for synced lyrics the current line follows the music.</summary>
public sealed partial class LyricsViewModel : ObservableObject, IDisposable
{
    private readonly PlayerViewModel _player;
    private readonly ILyricsService _lyrics;
    private TrackLyrics? _current;
    private string? _loadedTrackId;
    private CancellationTokenSource? _loading;
    private int _currentIndex = -1;

    public LyricsViewModel(PlayerViewModel player, ILyricsService lyrics)
    {
        _player = player;
        _lyrics = lyrics;
        StatusText = string.Empty;
        TrackTitle = string.Empty;
        TrackArtist = string.Empty;
    }

    /// <summary>The page scrolls to this line (index into <see cref="Lines"/>).</summary>
    public event EventHandler<int>? CurrentLineChanged;

    public ObservableCollection<LyricLineItem> Lines { get; } = [];

    [ObservableProperty]
    public partial string TrackTitle { get; set; }

    [ObservableProperty]
    public partial string TrackArtist { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string StatusText { get; set; }

    public bool HasStatus => StatusText.Length > 0;

    /// <summary>Starts following the player (the page appeared).</summary>
    public void Activate()
    {
        _player.PropertyChanged += OnPlayerPropertyChanged;
        _ = LoadAsync(_player.CurrentTrack);
    }

    /// <summary>Stops following the player, so the long-lived player does not keep the page alive.</summary>
    public void Deactivate()
    {
        _player.PropertyChanged -= OnPlayerPropertyChanged;
        _loading?.Cancel();
    }

    public void Dispose()
    {
        Deactivate();
        _loading?.Dispose();
    }

    /// <summary>Tapping a synced line jumps to it in the track.</summary>
    [RelayCommand]
    private Task SeekToLineAsync(LyricLineItem? item) =>
        item is not null && _current is { IsSynced: true } ? _player.SeekToAsync(item.Line.Time) : Task.CompletedTask;

    private void OnPlayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerViewModel.CurrentTrack))
        {
            _ = LoadAsync(_player.CurrentTrack);
        }
        else if (e.PropertyName == nameof(PlayerViewModel.PositionSeconds))
        {
            UpdateCurrentLine();
        }
    }

    private async Task LoadAsync(Track? track)
    {
        if (track?.Id == _loadedTrackId && track is not null)
        {
            return;
        }

        _loading?.Cancel();
        _loading?.Dispose();
        _loading = new CancellationTokenSource();
        var token = _loading.Token;

        _loadedTrackId = track?.Id;
        _current = null;
        _currentIndex = -1;
        Lines.Clear();
        TrackTitle = track?.Title ?? string.Empty;
        TrackArtist = track?.Artist ?? string.Empty;

        if (track is null)
        {
            StatusText = AppResources.Lyrics_NothingPlaying;
            return;
        }

        IsLoading = true;
        StatusText = AppResources.Lyrics_Loading;
        try
        {
            var lyrics = await _lyrics.GetLyricsAsync(track, token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            _current = lyrics;
            if (lyrics is null)
            {
                StatusText = AppResources.Lyrics_NotFound;
                return;
            }

            foreach (var line in lyrics.Lines)
            {
                Lines.Add(new LyricLineItem(line, lyrics.IsSynced));
            }

            StatusText = lyrics.IsSynced ? string.Empty : AppResources.Lyrics_Unsynced;
            UpdateCurrentLine();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Another track started, or the page was left.
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsLoading = false;
            }
        }
    }

    private void UpdateCurrentLine()
    {
        if (_current is not { IsSynced: true } lyrics || Lines.Count == 0)
        {
            return;
        }

        var index = lyrics.LineAt(TimeSpan.FromSeconds(_player.PositionSeconds));
        if (index == _currentIndex)
        {
            return;
        }

        if (_currentIndex >= 0 && _currentIndex < Lines.Count)
        {
            Lines[_currentIndex].IsCurrent = false;
        }

        _currentIndex = index;
        if (index >= 0)
        {
            Lines[index].IsCurrent = true;
            CurrentLineChanged?.Invoke(this, index);
        }
    }
}
