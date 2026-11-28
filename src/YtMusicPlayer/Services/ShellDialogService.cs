using YtMusicPlayer.Resources.Strings;

namespace YtMusicPlayer.Services;

/// <summary><see cref="IDialogService"/> using the native dialogs of .NET MAUI Shell.</summary>
public sealed class ShellDialogService : IDialogService
{
    public async Task<string?> ChooseAsync(string title, IReadOnlyList<string> options, string? destructive = null)
    {
#if WINDOWS
        // On a PC a context menu at the pointer (hover, keyboard, Esc), see Platforms/Windows/ContextMenu.
        if (Platforms.Windows.ContextMenu.Show(title, options, destructive) is { } menu)
        {
            return await menu;
        }
#endif

        var cancel = AppResources.Common_Cancel;
        var choice = await Shell.Current.DisplayActionSheetAsync(title, cancel, destructive, options.ToArray());
        return choice is null || choice == cancel ? null : choice;
    }

    public async Task<string?> PromptAsync(string title, string message, string? initialValue = null)
    {
        var text = await Shell.Current.DisplayPromptAsync(title, message, "OK", AppResources.Common_Cancel, initialValue: initialValue ?? string.Empty, maxLength: 100);
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    public Task<bool> ConfirmAsync(string title, string message, string accept) =>
        Shell.Current.DisplayAlertAsync(title, message, accept, AppResources.Common_Cancel);
}
