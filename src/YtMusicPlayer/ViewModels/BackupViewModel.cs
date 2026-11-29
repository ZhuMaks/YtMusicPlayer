using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Core.Backups;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.Services;

namespace YtMusicPlayer.ViewModels;

/// <summary>The "Backup" card in Settings: save the library to a file, restore it, the weekly copy.</summary>
public sealed partial class BackupViewModel : ObservableObject
{
    private readonly BackupService _backups;
    private readonly IDialogService _dialogs;
    private readonly PlayerViewModel _player;
    private readonly IDispatcher _dispatcher;

    public BackupViewModel(BackupService backups, IDialogService dialogs, PlayerViewModel player)
    {
        _backups = backups;
        _dialogs = dialogs;
        _player = player;
        _dispatcher = Dispatcher.GetForCurrentThread()
            ?? throw new InvalidOperationException("BackupViewModel must be created on the UI thread.");
        AutomaticText = string.Empty;
    }

    /// <summary>When the last weekly copy was made.</summary>
    [ObservableProperty]
    public partial string AutomaticText { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand), nameof(RestoreCommand))]
    public partial bool IsBusy { get; set; }

    private bool IsIdle => !IsBusy;

    public void Activate()
    {
        _backups.AutomaticBackupMade += OnAutomaticBackupMade;
        UpdateAutomaticText();
    }

    public void Deactivate() => _backups.AutomaticBackupMade -= OnAutomaticBackupMade;

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ExportAsync()
    {
        IsBusy = true;
        try
        {
            if (await _backups.ExportAsync())
            {
                _player.ShowInfo(AppResources.Backup_Saved);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"[Backup] Export failed: {ex}");
            _player.ShowInfo(AppResources.Backup_SaveFailed);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task RestoreAsync()
    {
        // Where from: a file, or one of the weekly copies kept on this device.
        var automatic = _backups.Automatic.List();
        var options = new List<string> { AppResources.Backup_FromFile };
        options.AddRange(automatic.Select(b => Loc.Format(AppResources.Backup_AutoItemFormat, Describe(b.CreatedAtUtc))));
        var choice = await _dialogs.ChooseAsync(AppResources.Backup_ChooseTitle, options);
        if (choice is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var index = options.IndexOf(choice);
            var file = index <= 0 ? await _backups.PickFileAsync() : await BackupService.ReadFileAsync(automatic[index - 1].Path);
            if (file is null)
            {
                return;
            }

            await using (file)
            {
                var manifest = LibraryBackup.ReadManifest(file);
                var message = Loc.Format(
                    AppResources.Backup_ConfirmFormat,
                    Describe(manifest.CreatedAtUtc),
                    manifest.Likes,
                    manifest.Playlists,
                    manifest.Plays);
                if (!await _dialogs.ConfirmAsync(AppResources.Backup_ConfirmTitle, message, AppResources.Backup_ConfirmAccept))
                {
                    return;
                }

                var result = await _backups.RestoreAsync(file);
                _player.ShowInfo(result.ChangedAnything
                    ? Loc.Format(AppResources.Backup_RestoredFormat, result.PlaysAdded)
                    : AppResources.Backup_NothingNew);
            }
        }
        catch (LibraryBackupException ex)
        {
            _player.ShowInfo(ex.IsFromNewerVersion ? AppResources.Backup_TooNew : AppResources.Backup_Invalid);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            System.Diagnostics.Debug.WriteLine($"[Backup] Restore failed: {ex}");
            _player.ShowInfo(AppResources.Backup_Invalid);
        }
        finally
        {
            IsBusy = false;
            UpdateAutomaticText();
        }
    }

    private void OnAutomaticBackupMade(object? sender, EventArgs e) => _dispatcher.Dispatch(UpdateAutomaticText);

    private void UpdateAutomaticText()
    {
        var last = _backups.Automatic.LastBackupUtc;
        AutomaticText = last is { } time
            ? Loc.Format(AppResources.Backup_AutoFormat, Describe(time), _backups.Automatic.List().Count)
            : AppResources.Backup_AutoNone;
    }

    private static string Describe(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
}
