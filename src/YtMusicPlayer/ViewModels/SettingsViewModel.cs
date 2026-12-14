using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Converters;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Downloads;
using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.Services;
using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.ViewModels;

/// <summary>Settings page: language, library sync, playback, history, about.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private static readonly Uri s_sourceCode = new("https://github.com/ZhuMaks/YtMusicPlayer");

    private readonly ILanguageService _languages;
    private readonly SearchViewModel _search;
    private readonly PlayerViewModel _player;
    private readonly IDialogService _dialogs;
    private readonly UpdateNotifier _updates;
    private readonly StallMonitor _stalls;
    private readonly IExternalBrowser _browser;
    private readonly IAuthService _auth;
    private readonly LibrarySyncService _sync;
    private readonly INavigationService _navigation;
    private readonly IDispatcher _dispatcher;
    private readonly DownloadManager _downloads;
    private readonly AppDownloadConditions _downloadConditions;
    private readonly PlaybackEnhancements _enhancements;
    private readonly SmartCacheScheduler _smartCache;

    public SettingsViewModel(
        ILanguageService languages,
        SearchViewModel search,
        PlayerViewModel player,
        IExternalBrowser browser,
        IAuthService auth,
        LibrarySyncService sync,
        INavigationService navigation,
        DownloadManager downloads,
        AppDownloadConditions downloadConditions,
        PlaybackEnhancements enhancements,
        SmartCacheScheduler smartCache,
        IDialogService dialogs,
        UpdateNotifier updates,
        StallMonitor stalls,
        BackupViewModel backup,
        GoogleSetupViewModel googleSetup)
    {
        Backup = backup;
        GoogleSetup = googleSetup;
        _stalls = stalls;
        DiagnosticsEnabled = stalls.IsEnabled;
        DiagnosticsSummaryText = string.Empty;
        DiagnosticsRecentText = string.Empty;
        _updates = updates;
        UpdateStatusText = string.Empty;
        _dialogs = dialogs;
        _smartCache = smartCache;
        _enhancements = enhancements;
        DownloadFolderText = DownloadLocations.Describe(downloads.Folder);
        SmartCacheUsageText = string.Empty;
        SmartCacheLimits = SmartCacheScheduler.LimitChoicesMb.Select(mb => SizeFormatter.Format(mb * 1024 * 1024)).ToArray();
        SmartCacheEnabled = smartCache.IsEnabled;
        var limitIndex = Math.Max(0, SmartCacheScheduler.LimitChoicesMb.ToList().IndexOf(smartCache.LimitMb));
        SelectedSmartCacheLimit = SmartCacheLimits[limitIndex];
        LevelVolume = enhancements.LevelVolume;
        SkipOffTopic = enhancements.SkipOffTopic;
        _downloads = downloads;
        _downloadConditions = downloadConditions;
        DownloadsWifiOnly = downloadConditions.WifiOnly;
        DownloadsSummaryText = string.Empty;
        CacheUsageText = string.Empty;
        _languages = languages;
        _search = search;
        _player = player;
        _browser = browser;
        _auth = auth;
        _sync = sync;
        _navigation = navigation;

        _dispatcher = Dispatcher.GetForCurrentThread()
            ?? throw new InvalidOperationException("SettingsViewModel must be created on the UI thread.");

        Languages = languages.Languages;
        SelectedLanguage = Languages.FirstOrDefault(l => l.Code == languages.CurrentCode) ?? Languages[0];
        SyncStatusText = string.Empty;
        CrashReportText = string.Empty;
        UpdateSyncStatus();
    }

    public IReadOnlyList<LanguageOption> Languages { get; }

    /// <summary>The "Backup" card.</summary>
    public BackupViewModel Backup { get; }

    /// <summary>The "Google sign-in" card: invite code or own project.</summary>
    public GoogleSetupViewModel GoogleSetup { get; }

    [ObservableProperty]
    public partial LanguageOption? SelectedLanguage { get; set; }

    public string VersionText { get; } = Loc.Format(AppResources.Settings_VersionFormat, AppInfo.Current.VersionString);

    [ObservableProperty]
    public partial string SyncStatusText { get; set; }

    [ObservableProperty]
    public partial bool IsSignedIn { get; set; }

    /// <summary>Signed out while sign-in is possible: offer the Account page.</summary>
    [ObservableProperty]
    public partial bool NeedsSignIn { get; set; }

    /// <summary>Signed in without Drive access: signing in again asks for it.</summary>
    [ObservableProperty]
    public partial bool NeedsSignInAgain { get; set; }

    /// <summary>True when the app closed with an error last time and the report is kept.</summary>
    [ObservableProperty]
    public partial bool HasCrashReport { get; set; }

    [ObservableProperty]
    public partial string CrashReportText { get; set; }

    /// <summary>Turn loud tracks down to one level; the user's own volume works on top.</summary>
    [ObservableProperty]
    public partial bool LevelVolume { get; set; }

    partial void OnLevelVolumeChanged(bool value) => _enhancements.LevelVolume = value;

    /// <summary>Skip talking, intros and credits in music videos.</summary>
    [ObservableProperty]
    public partial bool SkipOffTopic { get; set; }

    partial void OnSkipOffTopicChanged(bool value) => _enhancements.SkipOffTopic = value;


    /// <summary>Keep the most played tracks on the device by itself.</summary>
    [ObservableProperty]
    public partial bool SmartCacheEnabled { get; set; }

    partial void OnSmartCacheEnabledChanged(bool value)
    {
        if (_smartCache.IsEnabled != value)
        {
            _smartCache.IsEnabled = value;
        }
    }

    public IReadOnlyList<string> SmartCacheLimits { get; }

    [ObservableProperty]
    public partial string? SelectedSmartCacheLimit { get; set; }

    partial void OnSelectedSmartCacheLimitChanged(string? value)
    {
        var index = value is null ? -1 : SmartCacheLimits.ToList().IndexOf(value);
        if (index >= 0 && _smartCache.LimitMb != SmartCacheScheduler.LimitChoicesMb[index])
        {
            _smartCache.LimitMb = SmartCacheScheduler.LimitChoicesMb[index];
        }
    }

    /// <summary>"54 tracks · 312 MB" downloaded to this device.</summary>
    [ObservableProperty]
    public partial string DownloadsSummaryText { get; set; }

    /// <summary>Download only over Wi-Fi (a setting of this device).</summary>
    [ObservableProperty]
    public partial bool DownloadsWifiOnly { get; set; }

    partial void OnDownloadsWifiOnlyChanged(bool value) => _downloadConditions.WifiOnly = value;

    [RelayCommand]
    private Task OpenDownloadsAsync() => _navigation.OpenDownloadsAsync();

    /// <summary>Where new downloads go: "In the app (private)" or a path.</summary>
    [ObservableProperty]
    public partial string DownloadFolderText { get; set; }

    /// <summary>Lets the user choose the downloads folder, and moves the files already downloaded.</summary>
    [RelayCommand]
    private async Task ChangeDownloadFolderAsync()
    {
        var choice = await _dialogs.ChooseAsync(
            AppResources.Download_FolderTitle,
            new[] { AppResources.Download_FolderAppOption, AppResources.Download_FolderMusicOption, AppResources.Download_FolderPickOption });

        string? folder = null;
        if (choice == AppResources.Download_FolderAppOption)
        {
            folder = DownloadLocations.AppFolder;
        }
        else if (choice == AppResources.Download_FolderMusicOption)
        {
            folder = DownloadLocations.MusicFolder;
        }
        else if (choice == AppResources.Download_FolderPickOption)
        {
            var picked = await CommunityToolkit.Maui.Storage.FolderPicker.Default.PickAsync(CancellationToken.None);
            folder = picked.IsSuccessful ? picked.Folder?.Path : null;
        }

        if (folder is null || string.Equals(folder, _downloads.Folder, StringComparison.Ordinal))
        {
            return;
        }

        if (!await DownloadLocations.PrepareAsync(folder))
        {
            _player.ShowInfo(AppResources.Download_FolderNotWritable);
            return;
        }

        var count = _downloads.GetDownloaded().Count;
        if (count > 0 && await _dialogs.ConfirmAsync(
                AppResources.Download_MoveTitle,
                Loc.Format(AppResources.Download_MoveMessageFormat, count),
                AppResources.Download_MoveAccept))
        {
            try
            {
                var moved = await _downloads.MoveAllAsync(folder);
                _player.ShowInfo(Loc.Format(AppResources.Download_MovedFormat, moved));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _player.ShowInfo(Loc.Format(AppResources.Export_FailedFormat, ex.Message));
            }
        }
        else
        {
            _downloads.Folder = folder;
        }

        DownloadLocations.Save(folder);
        DownloadFolderText = DownloadLocations.Describe(folder);
    }

    private async Task UpdateDownloadsSummaryAsync()
    {
        await _downloads.InitializeAsync();
        var count = _downloads.GetDownloaded().Count;
        DownloadsSummaryText = count == 0
            ? AppResources.Download_Empty
            : $"{Loc.Format(AppResources.Common_TrackCountFormat, count)} · {SizeFormatter.Format(_downloads.TotalBytes)}";
        SmartCacheUsageText = Loc.Format(AppResources.SmartCache_UsedFormat, SizeFormatter.Format(_downloads.AutomaticBytes));
        CacheUsageText = Loc.Format(AppResources.Settings_CacheFormat, SizeFormatter.Format(await AppCache.GetSizeAsync()));
    }

    /// <summary>"Cache (covers, temporary files): 120 MB".</summary>
    [ObservableProperty]
    public partial string CacheUsageText { get; set; }

    [RelayCommand]
    private async Task ClearCacheAsync()
    {
        await AppCache.ClearAsync();
        CacheUsageText = Loc.Format(AppResources.Settings_CacheFormat, SizeFormatter.Format(await AppCache.GetSizeAsync()));
        _player.ShowInfo(AppResources.Settings_CacheCleared);
    }

    [ObservableProperty]
    public partial string SmartCacheUsageText { get; set; }

    /// <summary>Called when the page appears: the status follows the sync while the page is visible.</summary>
    public void Activate()
    {
        _ = UpdateDownloadsSummaryAsync();
        UpdateCrashReport();
        _sync.StateChanged += OnSyncStateChanged;
        _auth.SignInStateChanged += OnSyncStateChanged;
        UpdateSyncStatus();
        _stalls.Changed += OnStallsChanged;
        UpdateDiagnostics();
        Backup.Activate();
        GoogleSetup.Activate();
    }

    /// <summary>Called when the page disappears, so the singleton services don't keep this view model alive.</summary>
    public void Deactivate()
    {
        _sync.StateChanged -= OnSyncStateChanged;
        _auth.SignInStateChanged -= OnSyncStateChanged;
        _stalls.Changed -= OnStallsChanged;
        Backup.Deactivate();
        GoogleSetup.Deactivate();
    }

    /// <summary>Diagnostics: note the moments the interface did not respond (see StallMonitor).</summary>
    [ObservableProperty]
    public partial bool DiagnosticsEnabled { get; set; }

    partial void OnDiagnosticsEnabledChanged(bool value)
    {
        _stalls.IsEnabled = value;
        UpdateDiagnostics();
    }

    /// <summary>"Freezes: 12, longest 840 ms, average 210 ms".</summary>
    [ObservableProperty]
    public partial string DiagnosticsSummaryText { get; set; }

    /// <summary>The last few freezes, one per line: time, length, page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDiagnosticsRecent))]
    public partial string DiagnosticsRecentText { get; set; }

    public bool HasDiagnosticsRecent => DiagnosticsRecentText.Length > 0;

    [RelayCommand]
    private Task ShareDiagnosticsAsync() =>
        Share.Default.RequestAsync(new ShareTextRequest(DiagnosticsReport(), AppResources.Diag_Title));

    // On Windows the share window offers little; copying is the easy way to pass the report on.
    [RelayCommand]
    private async Task CopyDiagnosticsAsync()
    {
        await Clipboard.Default.SetTextAsync(DiagnosticsReport());
        _player.ShowInfo(AppResources.Common_CopiedToClipboard);
    }

    private string DiagnosticsReport()
    {
        var records = _stalls.Records;
        return string.Join(Environment.NewLine, new[]
        {
            $"YtMusicPlayer {AppInfo.Current.VersionString}, {DeviceInfo.Current.Manufacturer} {DeviceInfo.Current.Model}, {DeviceInfo.Current.Platform} {DeviceInfo.Current.VersionString}",
            Summary(records),
            string.Empty,
        }.Concat(records.Select(Line))
         .Concat(PlaybackErrorLog.Read() is { Count: > 0 } errors ? [string.Empty, "Playback errors:", .. errors] : []));
    }

    [RelayCommand]
    private void ClearDiagnostics()
    {
        PlaybackErrorLog.Clear();
        _stalls.Clear();
        UpdateDiagnostics();
    }

    private void OnStallsChanged(object? sender, EventArgs e) => _dispatcher.Dispatch(UpdateDiagnostics);

    private void UpdateDiagnostics()
    {
        var records = _stalls.Records;
        DiagnosticsSummaryText = Summary(records);
        var lines = records.TakeLast(8).Reverse().Select(Line).ToList();

        // The last playback failure, with its technical reason (YouTube changes show up here first).
        if (PlaybackErrorLog.Read() is { Count: > 0 } errors)
        {
            lines.Add(string.Empty);
            lines.Add(AppResources.Diag_LastPlaybackError);
            lines.Add(errors[^1]);
        }

        DiagnosticsRecentText = string.Join(Environment.NewLine, lines);
    }

    private static string Summary(IReadOnlyList<StallRecord> records) =>
        records.Count == 0
            ? AppResources.Diag_None
            : Loc.Format(AppResources.Diag_SummaryFormat, records.Count, records.Max(r => r.Milliseconds), (int)records.Average(r => r.Milliseconds));

    private static string Line(StallRecord r) =>
        $"{r.At:HH:mm:ss}  {r.Milliseconds,5} ms  {r.Page}";

    // Picking a language applies it at once (the UI is rebuilt in it).
    partial void OnSelectedLanguageChanged(LanguageOption? value)
    {
        if (value is not null && value.Code != _languages.CurrentCode)
        {
            _ = _languages.SetLanguageAsync(value.Code);
        }
    }

    /// <summary>Sends the report anywhere (Telegram, mail, ...) through the system share sheet.</summary>
    [RelayCommand]
    private async Task ShareCrashReportAsync()
    {
        if (HasCrashReport && CrashReporter.ReportPath is { } path)
        {
            await Share.Default.RequestAsync(new ShareFileRequest(AppResources.Crash_ShareTitle, new ShareFile(path)));
        }
    }

    [RelayCommand]
    private async Task CopyCrashReportAsync()
    {
        if (HasCrashReport && CrashReporter.ReportPath is { } path)
        {
            await Clipboard.Default.SetTextAsync(await File.ReadAllTextAsync(path));
            _player.ShowInfo(AppResources.Common_CopiedToClipboard);
        }
    }

    [RelayCommand]
    private void DeleteCrashReport()
    {
        CrashReporter.Delete();
        UpdateCrashReport();
    }

    private void UpdateCrashReport()
    {
        HasCrashReport = CrashReporter.ReportTime is not null;
        CrashReportText = CrashReporter.ReportTime is { } time
            ? Loc.Format(AppResources.Crash_LastFormat, time.ToString("g", CultureInfo.CurrentCulture))
            : string.Empty;
    }

    [RelayCommand]
    private void ClearSearchHistory()
    {
        _search.ClearHistoryCommand.Execute(null);
        _player.ShowInfo(AppResources.Settings_SearchHistoryCleared);
    }

    [RelayCommand]
    private Task OpenSourceCodeAsync() => _browser.OpenAsync(s_sourceCode);

    [RelayCommand]
    private Task SyncNowAsync() => _sync.SyncAsync();

    /// <summary>Under the "Check for updates" button: up to date, or the check failed (an offer is a dialog).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpdateStatus))]
    public partial string UpdateStatusText { get; set; }

    public bool HasUpdateStatus => UpdateStatusText.Length > 0;

    [RelayCommand]
    private async Task CheckForUpdatesAsync()
    {
        UpdateStatusText = AppResources.Settings_CheckingUpdates;
        UpdateStatusText = await _updates.CheckNowAsync() switch
        {
            UpdateCheckResult.UpToDate => AppResources.Settings_UpToDate,
            UpdateCheckResult.Failed => AppResources.Settings_UpdateCheckFailed,
            _ => string.Empty,
        };
    }

    // Google shows the consent page again (the app always asks with prompt=consent), now with Drive access.
    [RelayCommand]
    private async Task SignInAgainAsync()
    {
        try
        {
            await _auth.SignInAsync();
            await _sync.SyncAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SyncStatusText = Loc.Format(AppResources.Common_ErrorFormat, ex.Message);
        }
    }

    [RelayCommand]
    private Task OpenAccountAsync() => _navigation.OpenAccountAsync();

    // Events come from background threads; properties bound to the UI change on the UI thread.
    private void OnSyncStateChanged(object? sender, EventArgs e) => _dispatcher.Dispatch(UpdateSyncStatus);

    private void UpdateSyncStatus()
    {
        IsSignedIn = _auth.IsSignedIn;
        NeedsSignIn = _auth.IsConfigured && !_auth.IsSignedIn;
        NeedsSignInAgain = _sync.State == LibrarySyncState.Failed && _sync.LastError == LibrarySyncError.PermissionMissing;

        SyncStatusText = _sync.State switch
        {
            LibrarySyncState.Syncing => AppResources.Sync_InProgress,
            LibrarySyncState.UpToDate when _sync.LastSyncedAt is { } syncedAt => Loc.Format(AppResources.Sync_UpToDateFormat, FormatTime(syncedAt)),
            LibrarySyncState.Failed => FailureText(),
            _ when !_auth.IsConfigured => AppResources.Sync_NotConfigured,
            _ when !_auth.IsSignedIn => AppResources.Sync_SignedOut,
            _ => AppResources.Sync_Pending,
        };
    }

    private string FailureText() => _sync.LastError switch
    {
        LibrarySyncError.PermissionMissing => AppResources.Sync_PermissionMissing,
        LibrarySyncError.ServiceDisabled => AppResources.Sync_ServiceDisabled,
        LibrarySyncError.Network => AppResources.Sync_Offline,
        LibrarySyncError.UnsupportedFormat => AppResources.Sync_NewerVersion,
        _ => Loc.Format(AppResources.Sync_FailedFormat, _sync.LastErrorMessage ?? string.Empty),
    };

    // Today: just the time ("21:40"); earlier: date and time, in the user's format.
    private static string FormatTime(DateTimeOffset value)
    {
        var local = value.ToLocalTime();
        return local.ToString(local.Date == DateTime.Today ? "t" : "g", CultureInfo.CurrentCulture);
    }
}
