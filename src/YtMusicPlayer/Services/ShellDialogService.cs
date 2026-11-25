namespace YtMusicPlayer.Services;

/// <summary><see cref="IDialogService"/> using the native dialogs of .NET MAUI Shell.</summary>
public sealed class ShellDialogService : IDialogService
{
    private const string Cancel = "Скасувати";

    public async Task<string?> ChooseAsync(string title, IReadOnlyList<string> options, string? destructive = null)
    {
        var choice = await Shell.Current.DisplayActionSheetAsync(title, Cancel, destructive, options.ToArray());
        return choice is null or Cancel ? null : choice;
    }

    public async Task<string?> PromptAsync(string title, string message, string? initialValue = null)
    {
        var text = await Shell.Current.DisplayPromptAsync(title, message, "OK", Cancel, initialValue: initialValue ?? string.Empty, maxLength: 100);
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    public Task<bool> ConfirmAsync(string title, string message, string accept) =>
        Shell.Current.DisplayAlertAsync(title, message, accept, Cancel);
}
