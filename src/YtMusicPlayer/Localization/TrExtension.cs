using YtMusicPlayer.Resources.Strings;

namespace YtMusicPlayer.Localization;

/// <summary>
/// XAML markup extension for UI texts: <c>Text="{loc:Tr Home_YourMixes}"</c>.
/// </summary>
/// <remarks>
/// The text is read once, when the page is created. Changing the language rebuilds the Shell
/// (see <see cref="Services.LanguageService"/>), so every page is created again in the new
/// language - simpler than keeping a live binding on every label, and safe for trimming.
/// </remarks>
[ContentProperty(nameof(Key))]
[AcceptEmptyServiceProvider]
public sealed class TrExtension : IMarkupExtension<string>
{
    /// <summary>Resource key, e.g. "Nav_Home".</summary>
    public string Key { get; set; } = string.Empty;

    public string ProvideValue(IServiceProvider serviceProvider) => Get(Key);

    object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider) => ProvideValue(serviceProvider);

    /// <summary>Text for <paramref name="key"/> in the current language; "[key]" if it is missing,
    /// so a typo is visible on screen instead of an empty label.</summary>
    public static string Get(string key) =>
        AppResources.ResourceManager.GetString(key, AppResources.Culture) ?? $"[{key}]";
}
