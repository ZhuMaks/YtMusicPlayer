using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using YtMusicPlayer.Core.Playback;

namespace YtMusicPlayer.Platforms.Windows;

/// <summary>
/// Player keyboard shortcuts on Windows, as in YouTube Music / Spotify:
/// ← / → seek 5 seconds, Space play/pause, Ctrl+← / Ctrl+→ previous/next track.
/// </summary>
/// <remarks>
/// .NET MAUI has no cross-platform keyboard events, so this hooks the native WinUI window.
/// PreviewKeyDown runs before the focused control handles the key, so the shortcuts work
/// wherever the focus is - except in text boxes, where the keys must type and move the caret.
/// </remarks>
internal static class KeyboardShortcuts
{
    private static readonly TimeSpan s_seekStep = TimeSpan.FromSeconds(5);

    public static void Attach(Microsoft.UI.Xaml.Window window, PlayerService player)
    {
        if (window.Content is not Microsoft.UI.Xaml.UIElement root)
        {
            return;
        }

        root.PreviewKeyDown += (_, e) => OnPreviewKeyDown(e, player);
    }

    private static void OnPreviewKeyDown(KeyRoutedEventArgs e, PlayerService player)
    {
        if (e.OriginalSource is TextBox or AutoSuggestBox or PasswordBox)
        {
            return;
        }

        var ctrl = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(global::Windows.UI.Core.CoreVirtualKeyStates.Down);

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
}
