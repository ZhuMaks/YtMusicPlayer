using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.Services;
using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.ViewModels;

/// <summary>Settings page: language, playback, history, about.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private static readonly Uri s_sourceCode = new("https://github.com/ZhuMaks/YtMusicPlayer");

    private readonly ILanguageService _languages;
    private readonly SearchViewModel _search;
    private readonly PlayerViewModel _player;
    private readonly IExternalBrowser _browser;

    public SettingsViewModel(ILanguageService languages, SearchViewModel search, PlayerViewModel player, IExternalBrowser browser)
    {
        _languages = languages;
        _search = search;
        _player = player;
        _browser = browser;

        Languages = languages.Languages;
        SelectedLanguage = Languages.FirstOrDefault(l => l.Code == languages.CurrentCode) ?? Languages[0];
    }

    public IReadOnlyList<LanguageOption> Languages { get; }

    [ObservableProperty]
    public partial LanguageOption? SelectedLanguage { get; set; }

    public string VersionText { get; } = Loc.Format(AppResources.Settings_VersionFormat, AppInfo.Current.VersionString);

    // Picking a language applies it at once (the UI is rebuilt in it).
    partial void OnSelectedLanguageChanged(LanguageOption? value)
    {
        if (value is not null && value.Code != _languages.CurrentCode)
        {
            _ = _languages.SetLanguageAsync(value.Code);
        }
    }

    [RelayCommand]
    private void ClearSearchHistory()
    {
        _search.ClearHistoryCommand.Execute(null);
        _player.ShowInfo(AppResources.Settings_SearchHistoryCleared);
    }

    [RelayCommand]
    private Task OpenSourceCodeAsync() => _browser.OpenAsync(s_sourceCode);
}
