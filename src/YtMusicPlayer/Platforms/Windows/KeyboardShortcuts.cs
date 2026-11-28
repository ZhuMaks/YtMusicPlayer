using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using YtMusicPlayer.Core.Playback;
using YtMusicPlayer.Messages;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer.Platforms.Windows;

/// <summary>
/// Player keyboard shortcuts on Windows, as in YouTube Music / Spotify:
/// ← / → seek 5 seconds, Space play/pause, Ctrl+← / Ctrl+→ previous/next track,
/// ↑ / ↓ volume up / down by 5 %, M mute / unmute, Ctrl+F search.
/// </summary>
/// <remarks>
/// .NET MAUI has no cross-platform keyboard events, so this hooks the native WinUI window.
/// PreviewKeyDown runs before the focused control handles the key, so the shortcuts work
/// wherever the focus is - except in text boxes, where the keys must type and move the caret.
/// </remarks>
internal static class KeyboardShortcuts
{
    private static readonly TimeSpan s_seekStep = TimeSpan.FromSeconds(5);
    private const double VolumeStep = 0.05;

    public static void Attach(Microsoft.UI.Xaml.Window window, PlayerService player, PlayerViewModel viewModel)
    {
        if (window.Content is not Microsoft.UI.Xaml.UIElement root)
        {
            return;
        }

        root.PreviewKeyDown += (_, e) => OnPreviewKeyDown(e, player, viewModel);
    }

    private static void OnPreviewKeyDown(KeyRoutedEventArgs e, PlayerService player, PlayerViewModel viewModel)
    {
        var ctrl = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(global::Windows.UI.Core.CoreVirtualKeyStates.Down);

        // Ctrl+F works from anywhere, a text box included (as in a browser): open search, then the box.
        if (ctrl && e.Key == VirtualKey.F)
        {
            e.Handled = true;
            _ = OpenSearchAsync();
            return;
        }

        if (e.OriginalSource is TextBox or AutoSuggestBox or PasswordBox)
        {
            return;
        }

        // Volume goes through the view model: it moves the slider and is remembered for next time.
        // Rounded to whole steps, so 5 x up and 5 x down lands exactly where it started.
        if (!ctrl && e.Key is VirtualKey.Up or VirtualKey.Down)
        {
            var step = e.Key == VirtualKey.Up ? VolumeStep : -VolumeStep;
            viewModel.Volume = Math.Clamp(Math.Round((viewModel.Volume + step) / VolumeStep) * VolumeStep, 0, 1);
            e.Handled = true;
            return;
        }

        if (!ctrl && e.Key == VirtualKey.M)
        {
            viewModel.ToggleMuteCommand.Execute(null);
            e.Handled = true;
            return;
        }

        Task? action = (e.Key, ctrl) switch
        {
            (VirtualKey.Left, false) => player.SeekByAsync(-s_seekStep),
            (VirtualKey.Right, false) => player.SeekByAsync(s_seekStep),
            (VirtualKey.Left, true) => player.PreviousAsync(),
            (VirtualKey.Right, true) => player.NextAsync(),
            (VirtualKey.Space, _) => player.TogglePlayPauseAsync(),
            _ => null,
        };

        // Handled = true stops the focused control (a slider, a list) from also reacting to the key.
        e.Handled = action is not null;
    }

    private static async Task OpenSearchAsync()
    {
        if (Shell.Current is { } shell && shell.CurrentState.Location.OriginalString.TrimStart('/') != "search")
        {
            await shell.GoToAsync("//search", animate: false);
        }

        WeakReferenceMessenger.Default.Send(new FocusSearchMessage());
    }
}
