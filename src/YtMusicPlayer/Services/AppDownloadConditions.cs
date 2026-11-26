using YtMusicPlayer.Core.Abstractions;

namespace YtMusicPlayer.Services;

/// <summary>
/// "Download only over Wi-Fi": a setting of this device (not synced: a PC and a phone want
/// different things), checked against the current connection.
/// </summary>
public sealed class AppDownloadConditions : IDownloadConditions
{
    private const string WifiOnlyKey = "downloads.wifi-only";

    public AppDownloadConditions()
    {
        Connectivity.Current.ConnectivityChanged += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? Changed;

    public bool WifiOnly
    {
        get => Preferences.Default.Get(WifiOnlyKey, false);
        set
        {
            Preferences.Default.Set(WifiOnlyKey, value);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // Ethernet counts as Wi-Fi: what matters is "not mobile data".
    public bool CanDownloadNow =>
        Connectivity.Current.NetworkAccess == NetworkAccess.Internet
        && (!WifiOnly || Connectivity.Current.ConnectionProfiles.Any(p => p is ConnectionProfile.WiFi or ConnectionProfile.Ethernet));
}
