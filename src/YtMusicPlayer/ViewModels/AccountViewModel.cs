using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.Services;
using YtMusicPlayer.YouTube.Api;
using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.ViewModels;

/// <summary>ViewModel for the account page: Google sign-in and the user's YouTube playlists.</summary>
public sealed partial class AccountViewModel : ObservableObject, IDisposable
{
    private readonly IAuthService _auth;
    private readonly IPlaylistProvider _playlists;
    private readonly INavigationService _navigation;
    private readonly IDispatcher _dispatcher;
    private bool _initialized;

    public AccountViewModel(IAuthService auth, IPlaylistProvider playlists, INavigationService navigation, GoogleSetupViewModel setup)
    {
        // The account page lives as long as the app: it follows the project setup all the time.
        Setup = setup;
        Setup.Activate();
        _auth = auth;
        _playlists = playlists;
        _navigation = navigation;

        _dispatcher = Dispatcher.GetForCurrentThread()
            ?? throw new InvalidOperationException("AccountViewModel must be created on the UI thread.");

        UserName = string.Empty;
        UserEmail = string.Empty;
        StatusText = string.Empty;

        _auth.SignInStateChanged += OnSignInStateChanged;
        UpdateUser();
    }

    public ObservableCollection<PlaylistInfo> Playlists { get; } = [];

    public bool IsConfigured => _auth.IsConfigured;

    /// <summary>Invite code / own project, offered while sign-in is not possible.</summary>
    public GoogleSetupViewModel Setup { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSignedOut))]
    public partial bool IsSignedIn { get; set; }

    public bool IsSignedOut => !IsSignedIn;

    [ObservableProperty]
    public partial string UserName { get; set; }

    [ObservableProperty]
    public partial string UserEmail { get; set; }

    [ObservableProperty]
    public partial string? UserPictureUrl { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string StatusText { get; set; }

    public bool HasStatus => StatusText.Length > 0;

    /// <summary>Playlist the user tapped; opens it.</summary>
    [ObservableProperty]
    public partial PlaylistInfo? SelectedPlaylist { get; set; }

    public void Dispose() => _auth.SignInStateChanged -= OnSignInStateChanged;

    /// <summary>Runs once when the page first appears: restores the saved session.</summary>
    [RelayCommand]
    private async Task InitializeAsync()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;

        if (!_auth.IsConfigured)
        {
            StatusText = AppResources.Account_NotConfigured;
            return;
        }

        await RunBusyAsync(async () =>
        {
            if (await _auth.TryRestoreSessionAsync())
            {
                await LoadPlaylistsAsync();
            }
        });
    }

    [RelayCommand]
    private Task SignInAsync() => RunBusyAsync(async () =>
    {
        StatusText = AppResources.Account_FinishInBrowser;
        await _auth.SignInAsync();
        await LoadPlaylistsAsync();
    });

    [RelayCommand]
    private Task SignOutAsync() => RunBusyAsync(async () =>
    {
        await _auth.SignOutAsync();
        Playlists.Clear();
        StatusText = string.Empty;
    });

    [RelayCommand]
    private Task RefreshAsync() => RunBusyAsync(LoadPlaylistsAsync);

    partial void OnSelectedPlaylistChanged(PlaylistInfo? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedPlaylist = null;
        _ = _navigation.OpenPlaylistAsync(new PlaylistRequest(
            value.Title,
            value.ThumbnailUrl,
            ct => _playlists.GetTracksAsync(value.Id, ct)));
    }

    private async Task LoadPlaylistsAsync()
    {
        StatusText = AppResources.Account_LoadingPlaylists;
        var items = await _playlists.GetPlaylistsAsync();

        Playlists.Clear();
        foreach (var item in items)
        {
            // The provider uses English for the built-in list; the UI shows its own name.
            Playlists.Add(item.Id == YouTubePlaylistProvider.LikedVideosPlaylistId
                ? item with { Title = AppResources.Account_LikedOnYouTube }
                : item);
        }

        StatusText = string.Empty;
    }

    // One place for the busy flag and for turning exceptions into a message for the user.
    private async Task RunBusyAsync(Func<Task> action)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            StatusText = AppResources.Account_SignInTimeout;
        }
        catch (GoogleAuthException ex) when (ex.Error == "access_denied")
        {
            StatusText = AppResources.Account_SignInCancelled;
        }
        catch (GoogleAuthException ex) when (ex.IsInvalidGrant)
        {
            StatusText = AppResources.Account_SessionExpired;
        }
        catch (Exception ex)
        {
            StatusText = Loc.Format(AppResources.Common_ErrorFormat, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void UpdateUser()
    {
        var user = _auth.CurrentUser;
        IsSignedIn = user is not null;
        UserName = user?.Name ?? string.Empty;
        UserEmail = user?.Email ?? string.Empty;
        UserPictureUrl = user?.PictureUrl;
    }

    // Raised by the auth service, possibly on a background thread.
    // Also raised when the Google project was set up or removed (IsConfigured changes).
    private void OnSignInStateChanged(object? sender, EventArgs e) => _dispatcher.Dispatch(() =>
    {
        UpdateUser();
        OnPropertyChanged(nameof(IsConfigured));
        if (_auth.IsConfigured && StatusText == AppResources.Account_NotConfigured)
        {
            StatusText = string.Empty;
        }
        else if (!_auth.IsConfigured && !IsSignedIn)
        {
            Playlists.Clear();
            StatusText = AppResources.Account_NotConfigured;
        }
    });
}
