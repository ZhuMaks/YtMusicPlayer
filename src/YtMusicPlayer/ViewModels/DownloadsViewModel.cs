using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Converters;
using YtMusicPlayer.Core.Downloads;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.Services;

namespace YtMusicPlayer.ViewModels;

/// <summary>The "Downloads" page: what is on the device, what is still downloading, how much space it takes.</summary>
public sealed partial class DownloadsViewModel : ObservableObject
{
    private readonly DownloadManager _downloads;
    private readonly PlayerViewModel _player;
    private readonly IDialogService _dialogs;
    private readonly IDispatcher _dispatcher;
    private bool _refreshQueued;

    public DownloadsViewModel(DownloadManager downloads, PlayerViewModel player, IDialogService dialogs)
    {
        _downloads = downloads;
        _player = player;
        _dialogs = dialogs;
        _dispatcher = Dispatcher.GetForCurrentThread()
            ?? throw new InvalidOperationException("DownloadsViewModel must be created on the UI thread.");
        SummaryText = string.Empty;
        ProgressText = string.Empty;
    }

    public ObservableCollection<Track> Tracks { get; } = [];

    /// <summary>"54 tracks · 312 MB".</summary>
    [ObservableProperty]
    public partial string SummaryText { get; set; }

    /// <summary>What is downloading now, or that downloads wait for Wi-Fi; empty when idle.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProgress))]
    public partial string ProgressText { get; set; }

    public bool HasProgress => ProgressText.Length > 0;

    /// <summary>Where the files are. On Android the folder is private to the app (other apps cannot see it).</summary>
    public string LocationText => DownloadLocations.IsPrivate(_downloads.Folder)
        ? AppResources.Download_PrivateLocation
        : Loc.Format(AppResources.Download_LocationFormat, _downloads.Folder);

    /// <summary>On a PC the folder can be opened in Explorer.</summary>
    public bool CanOpenFolder { get; } = DeviceInfo.Platform == DevicePlatform.WinUI;

    [ObservableProperty]
    public partial bool HasTracks { get; set; }

    [ObservableProperty]
    public partial Track? SelectedTrack { get; set; }

    /// <summary>The page appeared: show the list and follow the downloads.</summary>
    public async Task ActivateAsync()
    {
        _downloads.Changed += OnDownloadsChanged;
        await _downloads.InitializeAsync();
        Refresh();
    }

    public void Deactivate() => _downloads.Changed -= OnDownloadsChanged;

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

    [ObservableProperty]
    public partial bool IsExporting { get; set; }

    /// <summary>Copies every downloaded track to the public Music folder (for other players).</summary>
    [RelayCommand]
    private async Task ExportAllAsync()
    {
        if (IsExporting || Tracks.Count == 0)
        {
            return;
        }

        IsExporting = true;
        try
        {
            var copied = await MusicFolderExporter.ExportAsync(_downloads.GetDownloaded());
            _player.ShowInfo(copied == 0
                ? AppResources.Export_AllThere
                : Loc.Format(AppResources.Export_DoneFormat, copied, MusicFolderExporter.LocationText));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _player.ShowInfo(Loc.Format(AppResources.Export_FailedFormat, ex.Message));
        }
        finally
        {
            IsExporting = false;
        }
    }

    [RelayCommand]
    private void OpenFolder()
    {
        if (!CanOpenFolder)
        {
            return;
        }

#if WINDOWS
        Directory.CreateDirectory(_downloads.Folder);
        System.Diagnostics.Process.Start("explorer.exe", _downloads.Folder);
#endif
    }

    [RelayCommand]
    private async Task DeleteAllAsync()
    {
        if (await _dialogs.ConfirmAsync(AppResources.Download_DeleteAllTitle, AppResources.Download_DeleteAllMessage, AppResources.Playlist_Delete))
        {
            await _downloads.RemoveAllAsync();
        }
    }

    partial void OnSelectedTrackChanged(Track? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedTrack = null;
        _ = _player.PlayAsync(Tracks.ToList(), Tracks.IndexOf(value));
    }

    // Many events per second while downloading: coalesce them into one refresh on the UI thread.
    private void OnDownloadsChanged(object? sender, DownloadChangedEventArgs e)
    {
        if (_refreshQueued)
        {
            return;
        }

        _refreshQueued = true;
        _dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(250), () =>
        {
            _refreshQueued = false;
            Refresh();
        });
    }

    private void Refresh()
    {
        var downloaded = _downloads.GetDownloaded();
        if (!downloaded.Select(d => d.Track.Id).SequenceEqual(Tracks.Select(t => t.Id)))
        {
            Tracks.Clear();
            foreach (var download in downloaded)
            {
                Tracks.Add(download.Track);
            }
        }

        HasTracks = Tracks.Count > 0;
        var automatic = downloaded.Count(d => d.IsAutomatic);
        SummaryText = !HasTracks
            ? AppResources.Download_Empty
            : automatic == 0
                ? $"{Loc.Format(AppResources.Common_TrackCountFormat, Tracks.Count)} · {SizeFormatter.Format(_downloads.TotalBytes)}"
                : $"{Loc.Format(AppResources.Common_TrackCountFormat, Tracks.Count)} · {SizeFormatter.Format(_downloads.TotalBytes)} · {Loc.Format(AppResources.SmartCache_InDownloadsFormat, automatic)}";

        var pending = _downloads.PendingCount;
        ProgressText = pending == 0
            ? string.Empty
            : _downloads.IsWaitingForConditions
                ? Loc.Format(AppResources.Download_WaitingFormat, pending)
                : Loc.Format(AppResources.Download_InProgressFormat, pending);
    }
}
