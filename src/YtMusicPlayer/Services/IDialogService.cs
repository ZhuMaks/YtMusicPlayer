namespace YtMusicPlayer.Services;

/// <summary>Simple dialogs for ViewModels (kept behind an interface so ViewModels don't call Shell).</summary>
public interface IDialogService
{
    /// <summary>Shows a list of actions; returns the chosen one, or null when cancelled.</summary>
    /// <param name="title">Heading of the sheet.</param>
    /// <param name="options">Ordinary actions.</param>
    /// <param name="destructive">An action shown in red (remove, delete), or null.</param>
    Task<string?> ChooseAsync(string title, IReadOnlyList<string> options, string? destructive = null);

    /// <summary>Asks for a line of text; returns null when cancelled or empty.</summary>
    Task<string?> PromptAsync(string title, string message, string? initialValue = null);

    /// <summary>Asks yes / no.</summary>
    Task<bool> ConfirmAsync(string title, string message, string accept);
}
