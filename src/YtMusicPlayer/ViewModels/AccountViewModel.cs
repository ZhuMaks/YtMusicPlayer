using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Messages;
using YtMusicPlayer.Services;
using YtMusicPlayer.YouTube.Api;
using YtMusicPlayer.YouTube.Auth;
using YtMusicPlayer.YouTube.Takeout;

namespace YtMusicPlayer.ViewModels;

/// <summary>ViewModel for the account page: Google sign-in and the user's YouTube playlists.</summary>
public sealed partial class AccountViewModel : ObservableObject, IDisposable
{
    // Created once (CA1861). Explicit arrays: the Windows interop generator needs concrete types (CsWinRT1032).
    private static readonly FilePickerFileType s_jsonFileType = new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        [DevicePlatform.WinUI] = new[] { ".json" },
        [DevicePlatform.Android] = new[] { "application/json" },
    });

    private readonly IAuthService _auth;
    private readonly IPlaylistProvider _playlists;
    private readonly INavigationService _navigation;
    private readonly ILibraryRepository _library;
    private readonly IExternalBrowser _browser;
    private readonly IDispatcher _dispatcher;
    private bool _initialized;

    public AccountViewModel(IAuthService auth, IPlaylistProvider playlists, INavigationService navigation, ILibraryRepository library, IExternalBrowser browser)
    {
        _browser = browser;
        _auth = auth;
        _playlists = playlists;
        _navigation = navigation;
        _library = library;
        ImportStatusText = string.Empty;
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

    [ObservableProperty]
    public partial bool IsImporting { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImportStatus))]
    public partial string ImportStatusText { get; set; }

    public bool HasImportStatus => ImportStatusText.Length > 0;

    /// <summary>Number of imported plays; the big import card is shown only while it is 0.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImportedHistory), nameof(ShowImportCard), nameof(ImportedSummary))]
    public partial int ImportedPlayCount { get; set; }

    public bool HasImportedHistory => ImportedPlayCount > 0;

    public bool ShowImportCard => ImportedPlayCount == 0;

    public string ImportedSummary => $"Історію YouTube імпортовано: {ImportedPlayCount} прослуховувань музики";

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
        ImportedPlayCount = await _library.GetImportedPlayCountAsync();

        if (!_auth.IsConfigured)
        {
            StatusText = "Вхід через Google не налаштовано: додайте файл google-client.local.json (інструкція в README).";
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
        StatusText = "Завершіть вхід у браузері, що відкрився…";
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

    [RelayCommand]
    private Task OpenTakeoutAsync() =>
        _browser.OpenAsync(new Uri("https://takeout.google.com/settings/takeout/custom/youtube"));

    /// <summary>Imports watch-history.json from Google Takeout into the local history.</summary>
    [RelayCommand]
    private async Task ImportHistoryAsync()
    {
        if (IsImporting)
        {
            return;
        }

        var file = await FilePicker.Default.PickAsync(new PickOptions
        {
            PickerTitle = "Виберіть watch-history.json з Google Takeout",
            FileTypes = s_jsonFileType,
        });
        if (file is null)
        {
            return;
        }

        IsImporting = true;
        ImportStatusText = "Читаю історію…";
        try
        {
            await using var stream = await file.OpenReadAsync();

            // Artists the user already listens to in the app help to tell songs from other videos.
            var knownArtists = (await _library.GetLikedTracksAsync())
                .Concat(await _library.GetRecentlyPlayedAsync(500))
                .Select(t => t.Artist)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Parsing a big file is CPU work: run it off the UI thread so the window stays responsive.
            var history = await Task.Run(() => TakeoutHistoryParser.ParseAsync(stream, knownArtists));

            ImportStatusText = $"Зберігаю {history.Plays.Count} прослуховувань…";
            await _library.ImportHistoryAsync(history.Plays);
            ImportedPlayCount = await _library.GetImportedPlayCountAsync();

            ImportStatusText = $"Готово: з {history.TotalEntries} записів історії музикою виявились {ImportedPlayCount}. Мікси на «Головній» оновлено.";
            WeakReferenceMessenger.Default.Send(new LibraryUpdatedMessage());
        }
        catch (FormatException ex)
        {
            ImportStatusText = ex.Message.Contains("JSON", StringComparison.Ordinal)
                ? "Це не JSON-файл історії. У Google Takeout для історії виберіть формат JSON."
                : $"Помилка: {ex.Message}";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ImportStatusText = $"Не вдалося імпортувати: {ex.Message}";
        }
        finally
        {
            IsImporting = false;
        }
    }

    /// <summary>Removes the imported history; plays from the app stay.</summary>
    [RelayCommand]
    private async Task ClearImportedHistoryAsync()
    {
        try
        {
            await _library.ClearImportedHistoryAsync();
            ImportedPlayCount = 0;
            ImportStatusText = "Імпортовану історію видалено.";
            WeakReferenceMessenger.Default.Send(new LibraryUpdatedMessage());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ImportStatusText = $"Не вдалося видалити: {ex.Message}";
        }
    }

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
        StatusText = "Завантажую плейлисти з YouTube…";
        var items = await _playlists.GetPlaylistsAsync();

        Playlists.Clear();
        foreach (var item in items)
        {
            // The provider uses English for the built-in list; the UI shows its own name.
            Playlists.Add(item.Id == YouTubePlaylistProvider.LikedVideosPlaylistId
                ? item with { Title = "Вподобані на YouTube" }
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
            StatusText = "Час на вхід вичерпано. Спробуйте ще раз.";
        }
        catch (GoogleAuthException ex) when (ex.Error == "access_denied")
        {
            StatusText = "Вхід скасовано.";
        }
        catch (GoogleAuthException ex) when (ex.IsInvalidGrant)
        {
            StatusText = "Сесія завершилась. Увійдіть ще раз.";
        }
        catch (Exception ex)
        {
            StatusText = $"Помилка: {ex.Message}";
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
    private void OnSignInStateChanged(object? sender, EventArgs e) => _dispatcher.Dispatch(UpdateUser);
}
