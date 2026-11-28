using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Collections;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Messages;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.Services;

namespace YtMusicPlayer.ViewModels;

/// <summary>
/// The desktop sidebar (YouTube Music style): main sections plus the user's own playlists.
/// One instance for the app; every page shows a sidebar bound to it.
/// </summary>
public sealed partial class SidebarViewModel : ObservableObject, IRecipient<PlaylistsChangedMessage>
{
    private const string ExpandedKey = "sidebar.expanded";

    private readonly IPlaylistRepository _playlists;
    private readonly IDialogService _dialogs;
    private readonly INavigationService _navigation;

    public SidebarViewModel(IPlaylistRepository playlists, IDialogService dialogs, INavigationService navigation)
    {
        _playlists = playlists;
        _dialogs = dialogs;
        _navigation = navigation;

        IsExpanded = Preferences.Default.Get(ExpandedKey, true);
        WeakReferenceMessenger.Default.Register(this);
        _ = RefreshAsync();
    }

    public BulkObservableCollection<PlaylistInfo> Playlists { get; } = [];

    [ObservableProperty]
    public partial PlaylistInfo? SelectedPlaylist { get; set; }

    /// <summary>Full sidebar (icons + names + playlists) or a narrow strip of icons, as the user chose.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShownExpanded))]
    public partial bool IsExpanded { get; set; }

    /// <summary>The window is too narrow for the full sidebar (set by the app frame).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShownExpanded))]
    public partial bool IsNarrowWindow { get; set; }

    /// <summary>
    /// What is shown: the user's choice, except that a narrow window gets the strip of icons, so the
    /// page keeps its room. The choice itself is kept and comes back when the window is wide again.
    /// </summary>
    public bool IsShownExpanded => IsExpanded && !IsNarrowWindow;

    // The choice is remembered between launches, like in YouTube Music.
    partial void OnIsExpandedChanged(bool value) => Preferences.Default.Set(ExpandedKey, value);

    [RelayCommand]
    private void ToggleExpanded()
    {
        // In a narrow window the button opens the full sidebar for now, without changing the choice.
        if (IsNarrowWindow && IsExpanded)
        {
            IsNarrowWindow = false;
            return;
        }

        IsExpanded = !IsExpanded;
    }

    public void Receive(PlaylistsChangedMessage message) => _ = RefreshAsync();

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
        await OpenAsync(new PlaylistInfo(id, name, 0, null, PlaylistSource.Local));
    }

    partial void OnSelectedPlaylistChanged(PlaylistInfo? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedPlaylist = null;
        _ = OpenAsync(value);
    }

    private Task OpenAsync(PlaylistInfo playlist) =>
        _navigation.OpenPlaylistAsync(new PlaylistRequest(
            playlist.Title,
            playlist.ThumbnailUrl,
            async ct => (await _playlists.GetAsync(playlist.Id, ct))?.Tracks ?? [],
            OwnPlaylistId: playlist.Id));

    private async Task RefreshAsync()
    {
        try
        {
            var items = await _playlists.GetPlaylistsAsync();
            Playlists.ReplaceAll(items);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"Sidebar refresh failed: {ex.Message}");
        }
    }
}
