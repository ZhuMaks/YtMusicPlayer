using YtMusicPlayer.Core.Updates;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.Services;

/// <summary>What a check for updates found.</summary>
public enum UpdateCheckResult
{
    UpToDate,
    Offered,
    Failed,
}

/// <summary>
/// Offers a newer version of the app when one is published: once a day at start, and on demand
/// from Settings. The download opens in the browser (an .apk on a phone, the installer on a PC).
/// </summary>
/// <remarks>
/// "Not now" at start is remembered for that version, so the same offer does not come back every
/// day; a newer version is offered again, and Settings always shows what it finds.
/// </remarks>
public sealed class UpdateNotifier
{
    private const string LastCheckKey = "updates.last-check";
    private const string DeclinedKey = "updates.declined";
    private static readonly TimeSpan s_checkEvery = TimeSpan.FromDays(1);

    // After start-up has settled: the first seconds belong to the home page and the first track.
    private static readonly TimeSpan s_startDelay = TimeSpan.FromSeconds(15);

    private readonly UpdateChecker _checker;
    private readonly IDialogService _dialogs;
    private readonly IExternalBrowser _browser;

    public UpdateNotifier(UpdateChecker checker, IDialogService dialogs, IExternalBrowser browser)
    {
        _checker = checker;
        _dialogs = dialogs;
        _browser = browser;
    }

    /// <summary>The daily check at start (fire and forget: it never throws).</summary>
    public async Task CheckOnStartAsync()
    {
        if (DateTime.UtcNow - Preferences.Default.Get(LastCheckKey, DateTime.MinValue) < s_checkEvery)
        {
            return;
        }

        await Task.Delay(s_startDelay).ConfigureAwait(false);
        AppRelease? release;
        try
        {
            release = await _checker.FindNewerAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return; // offline: the next start tries again
        }

        Preferences.Default.Set(LastCheckKey, DateTime.UtcNow);
        if (release is not null && Preferences.Default.Get(DeclinedKey, string.Empty) != release.Version.ToString())
        {
            await MainThread.InvokeOnMainThreadAsync(() => OfferAsync(release, rememberDecline: true)).ConfigureAwait(false);
        }
    }

    /// <summary>The "Check for updates" button of Settings.</summary>
    public async Task<UpdateCheckResult> CheckNowAsync()
    {
        AppRelease? release;
        try
        {
            release = await _checker.FindNewerAsync();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return UpdateCheckResult.Failed;
        }

        Preferences.Default.Set(LastCheckKey, DateTime.UtcNow);
        if (release is null)
        {
            return UpdateCheckResult.UpToDate;
        }

        await OfferAsync(release, rememberDecline: false);
        return UpdateCheckResult.Offered;
    }

    private async Task OfferAsync(AppRelease release, bool rememberDecline)
    {
        var accepted = await _dialogs.ConfirmAsync(
            AppResources.Update_Title,
            Loc.Format(AppResources.Update_MessageFormat, release.Version.ToString(3), AppInfo.Current.VersionString),
            AppResources.Update_Download);

        if (accepted)
        {
            var platform = DeviceInfo.Platform == DevicePlatform.Android ? UpdatePlatform.Android : UpdatePlatform.Windows;
            await _browser.OpenAsync(UpdateChecker.AssetFor(release, platform)?.DownloadUrl ?? release.PageUrl);
        }
        else if (rememberDecline)
        {
            Preferences.Default.Set(DeclinedKey, release.Version.ToString());
        }
    }
}
