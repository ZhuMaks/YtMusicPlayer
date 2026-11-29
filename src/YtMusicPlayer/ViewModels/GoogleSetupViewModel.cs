using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.Services;
using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.ViewModels;

/// <summary>
/// Setting up the Google project to sign in through (see <see cref="GoogleClientSetup"/>):
/// an invite code, or the user's own project. Shown on the Account page while sign-in is not
/// possible, and in Settings.
/// </summary>
public sealed partial class GoogleSetupViewModel : ObservableObject
{
    private static readonly FilePickerFileType s_jsonFiles = new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        [DevicePlatform.WinUI] = [".json"],
        [DevicePlatform.Android] = ["application/json", "text/plain", "application/octet-stream"],
    });

    private readonly GoogleClientSetup _setup;
    private readonly IDialogService _dialogs;
    private readonly IExternalBrowser _browser;
    private readonly PlayerViewModel _player;
    private readonly IDispatcher _dispatcher;

    public GoogleSetupViewModel(GoogleClientSetup setup, IDialogService dialogs, IExternalBrowser browser, PlayerViewModel player)
    {
        _setup = setup;
        _dialogs = dialogs;
        _browser = browser;
        _player = player;
        _dispatcher = Dispatcher.GetForCurrentThread()
            ?? throw new InvalidOperationException("GoogleSetupViewModel must be created on the UI thread.");
        StatusText = string.Empty;
        Update();
    }

    /// <summary>Through which project sign-in works now.</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotConfigured))]
    public partial bool IsConfigured { get; set; }

    public bool IsNotConfigured => !IsConfigured;

    /// <summary>A project set up on this device (it can be removed).</summary>
    [ObservableProperty]
    public partial bool CanRemove { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EnterCodeCommand), nameof(UseOwnProjectCommand), nameof(RemoveCommand))]
    public partial bool IsBusy { get; set; }

    private bool IsIdle => !IsBusy;

    /// <summary>Follows changes while the view is shown (the setup service lives for the whole app).</summary>
    public void Activate()
    {
        _setup.Changed -= OnChanged;
        _setup.Changed += OnChanged;
        Update();
    }

    public void Deactivate() => _setup.Changed -= OnChanged;

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task EnterCodeAsync()
    {
        var code = await _dialogs.PromptAsync(AppResources.GoogleSetup_CodeTitle, AppResources.GoogleSetup_CodeMessage);
        if (code is null)
        {
            return;
        }

        await RunAsync(() => _setup.UseInviteCodeAsync(code));
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task UseOwnProjectAsync()
    {
        if (DeviceInfo.Platform == DevicePlatform.Android)
        {
            // Google gives no file for an Android client: its id is pasted.
            var id = await _dialogs.PromptAsync(AppResources.GoogleSetup_ClientIdTitle, AppResources.GoogleSetup_ClientIdMessage);
            if (id is not null)
            {
                await RunAsync(() => _setup.UseOwnAndroidClientIdAsync(id));
            }

            return;
        }

        var file = await FilePicker.Default.PickAsync(new PickOptions { FileTypes = s_jsonFiles, PickerTitle = AppResources.GoogleSetup_OwnProject });
        if (file is null)
        {
            return;
        }

        await RunAsync(async () =>
        {
            var stream = await file.OpenReadAsync();
            await using (stream)
            {
                await _setup.UseOwnClientFileAsync(stream);
            }
        });
    }

    [RelayCommand]
    private Task OpenGuideAsync() => _browser.OpenAsync(GoogleClientSetup.GuideUrl);

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task RemoveAsync()
    {
        if (!await _dialogs.ConfirmAsync(AppResources.GoogleSetup_RemoveTitle, AppResources.GoogleSetup_RemoveMessage, AppResources.GoogleSetup_Remove))
        {
            return;
        }

        IsBusy = true;
        try
        {
            await _setup.RemoveAsync();
            _player.ShowInfo(AppResources.GoogleSetup_Removed);
        }
        finally
        {
            IsBusy = false;
        }
    }

    // One place for the busy flag and for turning failures into a message.
    private async Task RunAsync(Func<Task> action)
    {
        IsBusy = true;
        try
        {
            await action();
            _player.ShowInfo(AppResources.GoogleSetup_Done);
        }
        catch (InviteCodeException ex) when (ex.IsWrongCode)
        {
            _player.ShowInfo(AppResources.GoogleSetup_WrongCode);
        }
        catch (HttpRequestException)
        {
            _player.ShowInfo(AppResources.GoogleSetup_Offline);
        }
        catch (TaskCanceledException)
        {
            _player.ShowInfo(AppResources.GoogleSetup_Offline);
        }
        catch (FormatException)
        {
            _player.ShowInfo(DeviceInfo.Platform == DevicePlatform.Android ? AppResources.GoogleSetup_BadClientId : AppResources.GoogleSetup_BadFile);
        }
        catch (System.Text.Json.JsonException)
        {
            _player.ShowInfo(AppResources.GoogleSetup_BadFile);
        }
        catch (Exception ex) when (ex is InviteCodeException or IOException or UnauthorizedAccessException)
        {
            _player.ShowInfo(Loc.Format(AppResources.GoogleSetup_FailedFormat, ex.Message));
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OnChanged(object? sender, EventArgs e) => _dispatcher.Dispatch(Update);

    private void Update()
    {
        IsConfigured = _setup.Source != GoogleClientSource.None;
        CanRemove = _setup.Source is GoogleClientSource.Invite or GoogleClientSource.OwnProject;
        StatusText = _setup.Source switch
        {
            GoogleClientSource.BuiltIn => AppResources.GoogleSetup_StatusBuiltIn,
            GoogleClientSource.Invite => AppResources.GoogleSetup_StatusInvite,
            GoogleClientSource.OwnProject => AppResources.GoogleSetup_StatusOwn,
            _ => AppResources.GoogleSetup_StatusNone,
        };
    }
}
