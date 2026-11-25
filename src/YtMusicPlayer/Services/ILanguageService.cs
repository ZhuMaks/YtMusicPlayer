namespace YtMusicPlayer.Services;

/// <summary>A language the user can choose in Settings.</summary>
/// <param name="Code">Culture name ("uk", "en"); empty for "same as the system".</param>
/// <param name="Name">Name shown in the list.</param>
public sealed record LanguageOption(string Code, string Name);

/// <summary>The UI language: which one is chosen, and switching to another.</summary>
public interface ILanguageService
{
    /// <summary>Languages offered in Settings.</summary>
    IReadOnlyList<LanguageOption> Languages { get; }

    /// <summary>Code of the chosen language; empty when it follows the system.</summary>
    string CurrentCode { get; }

    /// <summary>Remembers and applies a language, then rebuilds the UI in it.</summary>
    Task SetLanguageAsync(string code);
}
