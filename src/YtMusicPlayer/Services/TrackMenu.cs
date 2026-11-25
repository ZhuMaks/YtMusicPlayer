using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Services;

/// <summary>
/// The "..." menu of a track, the same in every list. One instance lives in Application.Resources,
/// so the shared row template can bind to it from any page.
/// </summary>
public sealed partial class TrackMenu
{
    private const string PlayNextAction = "Відтворити наступним";
    private const string AddToQueueAction = "Додати в чергу";
    private const string AddToPlaylistAction = "Додати до плейлиста…";
    private const string RadioAction = "Радіо за цим треком";
    private const string NewPlaylistAction = "＋ Новий плейлист";

    // Explicit arrays rather than collection expressions typed as interfaces: the Windows interop
    // generator needs concrete types to stay trimming-safe (CsWinRT1032).
    private static readonly string[] s_actions = [PlayNextAction, AddToQueueAction, AddToPlaylistAction, RadioAction];

    private readonly PlayerViewModel _player;
    private readonly IPlaylistRepository _playlists;
    private readonly IDialogService _dialogs;

    public TrackMenu(PlayerViewModel player, IPlaylistRepository playlists, IDialogService dialogs)
    {
        _player = player;
        _playlists = playlists;
        _dialogs = dialogs;
    }

    /// <summary>Raised after a track was added to an own playlist (the library refreshes).</summary>
    public event EventHandler? PlaylistsChanged;

    [RelayCommand]
    private async Task ShowAsync(Track track)
    {
        // The page that is on screen decides whether (and how) a track can be taken out of its list.
        var host = Shell.Current?.CurrentPage?.BindingContext as ITrackListHost;

        var choice = await _dialogs.ChooseAsync(
            track.Title,
            s_actions,
            host?.RemoveActionText);

        switch (choice)
        {
            case PlayNextAction:
                _player.PlayNext(track);
                break;
            case AddToQueueAction:
                _player.AddToQueue(track);
                break;
            case AddToPlaylistAction:
                await AddToPlaylistAsync(track);
                break;
            case RadioAction:
                await _player.StartRadioAsync(track);
                break;
            case not null when host is not null && choice == host.RemoveActionText:
                await host.RemoveAsync(track);
                break;
        }
    }

    private async Task AddToPlaylistAsync(Track track)
    {
        var own = await _playlists.GetPlaylistsAsync();
        var choice = await _dialogs.ChooseAsync("Додати до плейлиста", own.Select(p => p.Title).Prepend(NewPlaylistAction).ToArray());
        if (choice is null)
        {
            return;
        }

        if (choice == NewPlaylistAction)
        {
            var name = await _dialogs.PromptAsync("Новий плейлист", "Назва плейлиста");
            if (name is null)
            {
                return;
            }

            await _playlists.CreateAsync(name, new[] { track });
            _player.ShowInfo($"Створено плейлист «{name}»");
        }
        else
        {
            var playlist = own.First(p => p.Title == choice);
            var added = await _playlists.AddTracksAsync(playlist.Id, new[] { track });
            _player.ShowInfo(added > 0 ? $"Додано до «{playlist.Title}»" : $"Трек уже є в «{playlist.Title}»");
        }

        PlaylistsChanged?.Invoke(this, EventArgs.Empty);
    }
}
