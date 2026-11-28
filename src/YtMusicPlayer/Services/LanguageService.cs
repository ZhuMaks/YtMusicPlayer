using System.Globalization;
using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Messages;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.Views;

namespace YtMusicPlayer.Services;

/// <summary>
/// UI language. Texts come from AppResources (.resx): .NET picks the translation that matches
/// CultureInfo.CurrentUICulture, falling back to English. This service sets that culture.
/// </summary>
public sealed class LanguageService : ILanguageService
{
    private const string LanguageKey = "app.language";

    // The system language, captured at startup before the app changes the culture, so "same as the
    // system" can be restored. Set explicitly in ApplySavedLanguage, not by a field initializer:
    // .NET may run a static initializer lazily, on first use of the field - by then the culture
    // would already be the saved one.
    private static CultureInfo s_systemCulture = CultureInfo.InvariantCulture;

    // Built on every read: "System default" itself is translated.
    public IReadOnlyList<LanguageOption> Languages => new LanguageOption[]
    {
        new(string.Empty, AppResources.Settings_LanguageSystem),

        // Language names are written in the language itself, as everywhere else.
        new("uk", "Українська"),
        new("en", "English"),
    };

    public string CurrentCode => Preferences.Default.Get(LanguageKey, string.Empty);

    /// <summary>Applies the remembered language. Called at startup, before any UI is created.</summary>
    public static void ApplySavedLanguage()
    {
        s_systemCulture = CultureInfo.CurrentUICulture;
        Apply(Preferences.Default.Get(LanguageKey, string.Empty));
    }

    public async Task SetLanguageAsync(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (code == CurrentCode)
        {
            return;
        }

        Preferences.Default.Set(LanguageKey, code);
        Apply(code);
        WeakReferenceMessenger.Default.Send(new LanguageChangedMessage());

        // XAML texts are read when a page is created, so the Shell (with all its pages) is built
        // again. View models are singletons and keep their state: what plays keeps playing.
        if (Application.Current?.Windows is [{ } window, ..])
        {
            // The app-wide sidebar and player bar too (YtMusicPlayer.Controls.SharedChrome).
            Controls.SharedChrome.Reset();
            var shell = new AppShell();
            window.Page = shell;

            // Back to where the user changed the language.
            await shell.GoToAsync(SettingsPage.Route, animate: false);
        }
    }

    private static void Apply(string code)
    {
        var culture = code.Length == 0 ? s_systemCulture : CultureInfo.GetCultureInfo(code);

        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        AppResources.Culture = culture;
    }
}
