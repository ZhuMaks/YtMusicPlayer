using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using YtMusicPlayer.Collections;
using YtMusicPlayer.Converters;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Playback;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Messages;
using YtMusicPlayer.Resources.Strings;
using YtMusicPlayer.Services;

namespace YtMusicPlayer.ViewModels;

/// <summary>
/// State and commands of the player bar and the "Up next" page. One instance for the whole app
/// (singleton), so every page shows the same player.
/// </summary>
public sealed partial class PlayerViewModel : ObservableObject, ITrackListHost, IRecipient<LibrarySyncedMessage>, IDisposable
{
    // Volume belongs to the device (a phone and a PC have different speakers): local preferences.
    private const string VolumeKey = "player.volume";

    // Autoplay follows the user to every device: synced settings (older versions kept it in preferences).
    private const string AutoplayKey = "player.autoplay";

    // The "Up next" list shows this many tracks (a radio queue can grow long).
    // The queue list shows this many earlier and later tracks around the playing one.
    // Fewer on a phone: there the earlier tracks sit between the player and what comes next.
    private static readonly int s_maxBeforeShown = DeviceInfo.Platform == DevicePlatform.Android ? 20 : 50;
    private const int MaxUpNextShown = 100;

    private readonly PlayerService _player;
    private readonly AutoplayService _autoplay;
    private readonly ISettingsRepository _settings;
    private readonly SleepTimer _sleepTimer;
    private readonly OffTopicSkipper _skipper;
    private readonly IHistoryRepository _history;
    private readonly IVideoStatsService _videoStats;
    private readonly ViewCounts _viewCounts;
    private readonly ILibraryRepository _library;
    private readonly INavigationService _navigation;
    private readonly IPlaylistRepository _playlists;
    private readonly IDialogService _dialogs;
    private readonly IDispatcher _dispatcher;
    private readonly IDispatcherTimer _progressTimer;
    private readonly IDispatcherTimer _infoTimer;

    // While the user drags the progress slider, the timer must not move it.
    private bool _isSeeking;
    private bool _applyingSettings;

    // Volume before muting, restored by the next click on the speaker icon.
    private double _volumeBeforeMute = 0.8;

    public PlayerViewModel(
        PlayerService player,
        AutoplayService autoplay,
        ILibraryRepository library,
        INavigationService navigation,
        IPlaylistRepository playlists,
        IDialogService dialogs,
        ISettingsRepository settings,
        SleepTimer sleepTimer,
        OffTopicSkipper skipper,
        IHistoryRepository history,
        IVideoStatsService videoStats,
        ViewCounts viewCounts,
        ICastController cast)
    {
        Cast = cast;
        _viewCounts = viewCounts;
        _history = history;
        _videoStats = videoStats;
        TrackStatsText = string.Empty;
        _skipper = skipper;
        _sleepTimer = sleepTimer;
        SleepTimerText = AppResources.Sleep_Button;
        SleepTimerCaption = AppResources.Sleep_Short;
        _settings = settings;
        _player = player;
        _autoplay = autoplay;
        _library = library;
        _navigation = navigation;
        _playlists = playlists;
        _dialogs = dialogs;

        // Created on the UI thread (first resolved by a page), so this is the UI dispatcher.
        _dispatcher = Dispatcher.GetForCurrentThread()
            ?? throw new InvalidOperationException("PlayerViewModel must be created on the UI thread.");

        PositionText = TimeFormatter.Format(TimeSpan.Zero);
        DurationText = TimeFormatter.Format(TimeSpan.Zero);
        DurationSeconds = 1;
        ErrorText = string.Empty;

        // Preferences = small key/value storage provided by MAUI on every platform.
        // Setting the properties here also applies them (see the OnXChanged methods).
        Volume = Preferences.Default.Get(VolumeKey, 0.8);
        IsAutoplayEnabled = true;
        _ = LoadSettingsAsync(migrate: true);
        WeakReferenceMessenger.Default.Register<LibrarySyncedMessage>(this);

        // Named handlers (not lambdas) so they can be unsubscribed in Dispose.
        _player.StateChanged += OnPlayerStateChanged;
        _player.Queue.CurrentChanged += OnQueueCurrentChanged;
        _player.Queue.Changed += OnQueueChanged;
        _player.PlaybackFailed += OnPlaybackFailed;
        _autoplay.RadioFailed += OnRadioFailed;
        _sleepTimer.Changed += OnSleepTimerChanged;

        // Polls the player position for the progress bar.
        _progressTimer = _dispatcher.CreateTimer();
        _progressTimer.Interval = TimeSpan.FromMilliseconds(500);
        _progressTimer.Tick += OnProgressTick;
        _progressTimer.Start();

        // Hides the short confirmation message ("Added to ...") after a few seconds.
        _infoTimer = _dispatcher.CreateTimer();
        _infoTimer.Interval = TimeSpan.FromSeconds(3);
        _infoTimer.IsRepeating = false;
        _infoTimer.Tick += (_, _) => InfoText = string.Empty;
        InfoText = string.Empty;
    }

    /// <summary>Raised after the user likes or unlikes a track (the library page refreshes).</summary>
    public event EventHandler? LibraryChanged;

    /// <summary>Tracks after the current one, for the "Up next" page.</summary>
    /// <summary>The queue around the playing track: earlier tracks, the current one, the next ones.</summary>
    public BulkObservableCollection<QueueEntry> QueueEntries { get; } = [];

    /// <summary>Position of the playing track in <see cref="QueueEntries"/> (-1 when nothing plays).</summary>
    public int CurrentEntryIndex { get; private set; } = -1;

    /// <summary>Raised after <see cref="QueueEntries"/> was rebuilt, so the page can scroll to the playing track.</summary>
    public event EventHandler? QueueEntriesChanged;

    /// <summary>Track shown in the player bar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCurrentTrack))]
    public partial Track? CurrentTrack { get; set; }

    /// <summary>"Played 14 times · 1.2B views on YouTube", under the artist in Now playing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTrackStats))]
    public partial string TrackStatsText { get; set; }

    public bool HasTrackStats => TrackStatsText.Length > 0;

    partial void OnCurrentTrackChanged(Track? value)
    {
        TrackStatsText = string.Empty;
        if (value is not null)
        {
            _ = LoadTrackStatsAsync(value);
        }
    }

    // Both numbers are extras: whatever fails is simply left out.
    private async Task LoadTrackStatsAsync(Track track)
    {
        var plays = 0;
        long? views = null;
        try
        {
            var viewsTask = _videoStats.GetViewCountAsync(track.Id);
            plays = await _history.GetPlayCountAsync(track.Id);
            views = await viewsTask;
            if (views is { } known)
            {
                _viewCounts.Remember(new Dictionary<string, long> { [track.Id] = known });
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"[Player] Track stats: {ex.Message}");
        }

        var parts = new List<string>(2);
        if (plays > 0)
        {
            parts.Add(Plural.Format(plays, AppResources.Stats_PlayedOneFormat, AppResources.Stats_PlayedFewFormat, AppResources.Stats_PlayedManyFormat));
        }

        if (views is { } count)
        {
            parts.Add(count >= 10_000
                ? Loc.Format(AppResources.Stats_ViewsCompactFormat, CountFormatter.Compact(count))
                : Plural.Format(count, AppResources.Stats_ViewsOneFormat, AppResources.Stats_ViewsFewFormat, AppResources.Stats_ViewsManyFormat));
        }

        OnUi(() =>
        {
            // Another track may be playing by now.
            if (CurrentTrack?.Id == track.Id)
            {
                TrackStatsText = string.Join(" · ", parts);
            }
        });
    }


    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayPauseIcon), nameof(PlayPauseIconLight))]
    public partial bool IsPlaying { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShuffleOpacity))]
    public partial bool IsShuffled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RepeatIcon), nameof(RepeatOpacity))]
    public partial RepeatMode RepeatMode { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LikeIcon))]
    public partial bool IsLiked { get; set; }

    /// <summary>Continue with similar tracks when the queue ends (as on YouTube).</summary>
    [ObservableProperty]
    public partial bool IsAutoplayEnabled { get; set; }

    /// <summary>Volume from 0.0 to 1.0, bound to the volume slider.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VolumeIcon))]
    public partial double Volume { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Progress))]
    public partial double PositionSeconds { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Progress))]
    public partial double DurationSeconds { get; set; }

    /// <summary>Position as 0..1, for the thin progress line of the phone mini player.</summary>
    public double Progress => DurationSeconds > 0 ? Math.Clamp(PositionSeconds / DurationSeconds, 0, 1) : 0;

    [ObservableProperty]
    public partial string PositionText { get; set; }

    [ObservableProperty]
    public partial string DurationText { get; set; }

    /// <summary>Last playback error, shown in the player bar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorText { get; set; }

    /// <summary>"Up next" track the user tapped; plays it.</summary>
    [ObservableProperty]
    public partial QueueEntry? SelectedQueueEntry { get; set; }

    public bool HasCurrentTrack => CurrentTrack is not null;

    public bool HasError => ErrorText.Length > 0;

    /// <summary>Short confirmation shown in the player bar for a few seconds.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInfo))]
    public partial string InfoText { get; set; }

    public bool HasInfo => InfoText.Length > 0;

    // ITrackListHost: on the "Up next" page the "..." menu takes a track out of the queue.
    public string? RemoveActionText => AppResources.Player_RemoveFromQueue;

    // Icons are file names of SVGs from Resources/Images (compiled to PNG by MauiImage).
    public string PlayPauseIcon => IsPlaying ? "icon_pause_dark.png" : "icon_play_dark.png";

    public string PlayPauseIconLight => IsPlaying ? "icon_pause.png" : "icon_play.png";

    /// <summary>Playing on a TV or Chromecast (the button shows only where casting is possible).</summary>
    public ICastController Cast { get; }

    public string LikeIcon => IsLiked ? "icon_heart.png" : "icon_heart_outline.png";

    public string RepeatIcon => RepeatMode == RepeatMode.One ? "icon_repeat_one.png" : "icon_repeat.png";

    public string VolumeIcon => Volume == 0 ? "icon_volume_off.png" : "icon_volume.png";

    // Inactive toggles are dimmed instead of using extra icons.
    public double ShuffleOpacity => IsShuffled ? 1 : 0.45;

    public double RepeatOpacity => RepeatMode == RepeatMode.Off ? 0.45 : 1;

    /// <summary>
    /// The playlist or mix the queue was started from (its id), or null for a radio, a search
    /// result or a single track. Cards and playlist pages compare it with their own id to show
    /// "playing now".
    /// </summary>
    [ObservableProperty]
    public partial string? CurrentSourceId { get; set; }

    /// <summary>Plays <paramref name="tracks"/> starting at <paramref name="startIndex"/>.</summary>
    /// <param name="tracks">The new queue.</param>
    /// <param name="startIndex">Where to start in it.</param>
    /// <param name="sourceId">The playlist or mix the tracks come from (see <see cref="CurrentSourceId"/>).</param>
    public Task PlayAsync(IReadOnlyList<Track> tracks, int startIndex, string? sourceId = null)
    {
        ErrorText = string.Empty;
        CurrentSourceId = sourceId;
        return _player.PlayAsync(tracks, startIndex);
    }

    /// <summary>Plays <paramref name="seed"/> and queues similar tracks after it.</summary>
    public Task StartRadioAsync(Track seed)
    {
        ErrorText = string.Empty;
        CurrentSourceId = null;
        return _autoplay.StartRadioAsync(seed);
    }

    /// <summary>Label of the sleep timer button: "Sleep timer", or the time left.</summary>
    [ObservableProperty]
    public partial string SleepTimerText { get; set; }

    [ObservableProperty]
    public partial bool IsSleepTimerActive { get; set; }

    /// <summary>Short caption under the timer button on the phone: "Timer", or the time left.</summary>
    [ObservableProperty]
    public partial string SleepTimerCaption { get; set; }

    /// <summary>Jumps to a position in the current track (e.g. a tapped lyrics line).</summary>
    public Task SeekToAsync(TimeSpan position) => _player.SeekAsync(position);

    [RelayCommand]
    private Task OpenLyricsAsync() => _navigation.OpenLyricsAsync();

    /// <summary>The author page of the playing track (a tap on the artist name in Now playing).</summary>
    [RelayCommand]
    private Task OpenArtistAsync() => CurrentTrack is { } track ? _navigation.OpenArtistAsync(track) : Task.CompletedTask;

    /// <summary>Asks when to stop the music: in some minutes, at the end of the track, or turns the timer off.</summary>
    [RelayCommand]
    private async Task SetSleepTimerAsync()
    {
        var minutes = new[] { 15, 30, 45, 60 };
        var options = minutes.Select(m => Loc.Format(AppResources.Sleep_MinutesFormat, m)).Append(AppResources.Sleep_EndOfTrack).ToArray();
        var choice = await _dialogs.ChooseAsync(
            AppResources.Sleep_Title,
            options,
            destructive: _sleepTimer.IsActive ? AppResources.Sleep_Off : null);

        if (choice is null)
        {
            return;
        }

        if (choice == AppResources.Sleep_Off)
        {
            _sleepTimer.Cancel();
        }
        else if (choice == AppResources.Sleep_EndOfTrack)
        {
            _sleepTimer.StartEndOfTrack();
        }
        else if (Array.IndexOf(options, choice) is var index and >= 0 && index < minutes.Length)
        {
            _sleepTimer.Start(TimeSpan.FromMinutes(minutes[index]));
        }
    }

    private void OnSleepTimerChanged(object? sender, EventArgs e) => OnUi(UpdateSleepTimerText);

    private void UpdateSleepTimerText()
    {
        IsSleepTimerActive = _sleepTimer.IsActive;
        SleepTimerText = _sleepTimer.Remaining is { } left
            ? Loc.Format(AppResources.Sleep_RemainingFormat, TimeFormatter.Format(left))
            : _sleepTimer.StopsAtEndOfTrack ? AppResources.Sleep_UntilTrackEnd : AppResources.Sleep_Button;
        SleepTimerCaption = _sleepTimer.Remaining is { } remaining
            ? TimeFormatter.Format(remaining)
            : _sleepTimer.StopsAtEndOfTrack ? AppResources.Sleep_EndShort : AppResources.Sleep_Short;
    }

    /// <summary>Continues what another device was playing, from where it stopped.</summary>
    public Task ResumeAsync(PlaybackSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        ErrorText = string.Empty;
        CurrentSourceId = null;
        return _player.ResumeAsync(session.Tracks, session.Position);
    }

    /// <summary>Re-reads whether the current track is liked (sync may have changed it on another device).</summary>
    public async Task RefreshLikeAsync()
    {
        if (CurrentTrack is not { } track)
        {
            return;
        }

        try
        {
            IsLiked = await _library.IsLikedAsync(track.Id);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Keep showing the last known state; the next track start reads it again.
        }
    }

    /// <summary>Shows a short confirmation in the player bar.</summary>
    public void ShowInfo(string message)
    {
        InfoText = message;
        _infoTimer.Stop();
        _infoTimer.Start();
    }

    /// <summary>Plays the track right after the current one.</summary>
    public void PlayNext(Track track)
    {
        _player.Queue.PlayNext(track);
        ShowInfo(Loc.Format(AppResources.Player_PlaysNextFormat, track.Title));
    }

    /// <summary>Adds the track to the end of the queue.</summary>
    public void AddToQueue(Track track)
    {
        _player.Queue.EnqueueRange(new[] { track });
        ShowInfo(Loc.Format(AppResources.Player_AddedToQueueFormat, track.Title));
    }

    /// <summary>Takes the track out of the upcoming queue (it can still appear in other lists).</summary>
    public void RemoveFromQueue(string trackId) => _player.Queue.RemoveUpcoming(trackId);

    public Task RemoveAsync(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);
        RemoveFromQueue(track.Id);
        return Task.CompletedTask;
    }

    /// <summary>Turns shuffle on (used by "Shuffle play" buttons).</summary>
    public void EnableShuffle()
    {
        IsShuffled = true;
        _player.Queue.SetShuffle(true);
    }

    public void Dispose()
    {
        _sleepTimer.Changed -= OnSleepTimerChanged;
        _progressTimer.Stop();
        _progressTimer.Tick -= OnProgressTick;
        _infoTimer.Stop();
        _player.StateChanged -= OnPlayerStateChanged;
        _player.Queue.CurrentChanged -= OnQueueCurrentChanged;
        _player.Queue.Changed -= OnQueueChanged;
        _player.PlaybackFailed -= OnPlaybackFailed;
        _autoplay.RadioFailed -= OnRadioFailed;
    }

    [RelayCommand]
    private Task TogglePlayPauseAsync() => _player.TogglePlayPauseAsync();

    [RelayCommand]
    private Task NextAsync() => _player.NextAsync();

    [RelayCommand]
    private Task PreviousAsync() => _player.PreviousAsync();

    [RelayCommand]
    private void ToggleShuffle()
    {
        IsShuffled = !IsShuffled;
        _player.Queue.SetShuffle(IsShuffled);
    }

    [RelayCommand]
    private void CycleRepeat()
    {
        RepeatMode = RepeatMode switch
        {
            RepeatMode.Off => RepeatMode.All,
            RepeatMode.All => RepeatMode.One,
            _ => RepeatMode.Off,
        };
        _player.Queue.RepeatMode = RepeatMode;
    }

    [RelayCommand]
    private void ToggleMute()
    {
        if (Volume > 0)
        {
            _volumeBeforeMute = Volume;
            Volume = 0;
        }
        else
        {
            Volume = _volumeBeforeMute;
        }
    }

    /// <summary>Replaces the queue with a radio built from the current track.</summary>
    [RelayCommand]
    private Task StartRadioFromCurrentAsync() =>
        CurrentTrack is { } track ? StartRadioAsync(track) : Task.CompletedTask;

    [RelayCommand]
    private Task ToggleQueuePageAsync() => _navigation.ToggleQueueAsync();

    /// <summary>
    /// Keeps what plays now (current track + up next, in the current order) as an own playlist,
    /// e.g. a radio the user liked and arranged.
    /// </summary>
    [RelayCommand]
    private async Task SaveQueueAsPlaylistAsync()
    {
        if (CurrentTrack is not { } current)
        {
            return;
        }

        var name = await _dialogs.PromptAsync(
            AppResources.Common_SaveAsPlaylist,
            AppResources.Common_PlaylistName,
            Loc.Format(AppResources.Player_QueueDefaultNameFormat, current.Title));
        if (name is null)
        {
            return;
        }

        var tracks = _player.Queue.Upcoming.Prepend(current).ToList();
        await _playlists.CreateAsync(name, tracks);
        WeakReferenceMessenger.Default.Send(new PlaylistsChangedMessage());
        ShowInfo(Loc.Format(AppResources.Player_QueueSavedFormat, name, tracks.Count));
    }

    /// <summary>
    /// Stores the order after the user dragged a track in "Up next" (called by the page:
    /// the list has already moved the item, the queue follows it).
    /// </summary>
    [RelayCommand]
    private void SaveUpNextOrder()
    {
        // The rows below the playing one, in their new order, are the new "up next". A row dragged
        // above the playing track is not moved into the past: it simply keeps its place.
        var current = QueueEntries.ToList().FindIndex(e => e.IsCurrent);
        var upcoming = QueueEntries.Skip(current + 1).Where(e => e.Kind == QueueEntryKind.Next).Select(e => e.Track.Id).ToList();
        _player.Queue.ReorderUpcoming(upcoming);
    }

    [RelayCommand]
    private async Task ToggleLikeAsync()
    {
        if (CurrentTrack is not { } track)
        {
            return;
        }

        // Optimistic update: the heart changes at once, the database catches up.
        IsLiked = !IsLiked;
        try
        {
            await _library.SetLikedAsync(track, IsLiked);
            LibraryChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            IsLiked = !IsLiked;
            ErrorText = Loc.Format(AppResources.Player_LikeFailedFormat, ex.Message);
        }
    }

    [RelayCommand]
    private void SeekStarted() => _isSeeking = true;

    [RelayCommand]
    private async Task SeekCompletedAsync()
    {
        await _player.SeekAsync(TimeSpan.FromSeconds(PositionSeconds));
        _isSeeking = false;
    }

    // Generated partial methods: run whenever the property changes.
    partial void OnVolumeChanged(double value)
    {
        _player.Volume = value;
        Preferences.Default.Set(VolumeKey, value);
    }

    partial void OnIsAutoplayEnabledChanged(bool value)
    {
        _autoplay.IsEnabled = value;

        // A value loaded from the store is not a new change (it would get a new time and "win" everywhere).
        if (!_applyingSettings)
        {
            _ = SaveSettingAsync(AutoplayKey, value);
        }
    }

    // Another device may have changed settings or likes.
    public void Receive(LibrarySyncedMessage message)
    {
        _ = LoadSettingsAsync(migrate: false);
        _ = RefreshLikeAsync();
    }

    private async Task LoadSettingsAsync(bool migrate)
    {
        try
        {
            if (migrate && Preferences.Default.ContainsKey(AutoplayKey))
            {
                await _settings.SetIfMissingAsync(AutoplayKey, BoolText(Preferences.Default.Get(AutoplayKey, true)));
                Preferences.Default.Remove(AutoplayKey);
            }

            if (await _settings.GetAsync(AutoplayKey) is { } autoplay)
            {
                _applyingSettings = true;
                try
                {
                    IsAutoplayEnabled = bool.TryParse(autoplay, out var enabled) && enabled;
                }
                finally
                {
                    _applyingSettings = false;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"[Player] Loading settings failed: {ex}");
        }
    }

    private async Task SaveSettingAsync(string key, bool value)
    {
        try
        {
            await _settings.SetAsync(key, BoolText(value));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"[Player] Saving the setting {key} failed: {ex}");
        }
    }

    private static string BoolText(bool value) => value ? "true" : "false";

    // A tap on an earlier track goes back to it, on a later one jumps ahead to it.
    partial void OnSelectedQueueEntryChanged(QueueEntry? value)
    {
        if (value is null)
        {
            return;
        }

        SelectedQueueEntry = null;
        _ = value.Kind switch
        {
            QueueEntryKind.Before => _player.JumpToHistoryAsync(value.Index),
            QueueEntryKind.Next => _player.JumpToUpcomingAsync(value.Index),
            _ => Task.CompletedTask,
        };
    }

    private void OnQueueCurrentChanged(object? sender, Track? track) => OnUi(() =>
    {
        CurrentTrack = track;
        ErrorText = string.Empty;
        _ = OnTrackStartedAsync(track);
    });

    private void OnQueueChanged(object? sender, EventArgs e) => OnUi(() =>
    {
        var queue = _player.Queue;
        var history = queue.History;
        var skip = Math.Max(0, history.Count - s_maxBeforeShown);
        var entries = new List<QueueEntry>(s_maxBeforeShown + 1 + MaxUpNextShown);
        for (var i = skip; i < history.Count; i++)
        {
            entries.Add(new QueueEntry(history[i], QueueEntryKind.Before, i));
        }

        CurrentEntryIndex = -1;
        if (queue.Current is { } current)
        {
            CurrentEntryIndex = entries.Count;
            entries.Add(new QueueEntry(current, QueueEntryKind.Current, 0));
        }

        var upcoming = queue.Upcoming;
        for (var i = 0; i < upcoming.Count && i < MaxUpNextShown; i++)
        {
            entries.Add(new QueueEntry(upcoming[i], QueueEntryKind.Next, i));
        }

        QueueEntries.ReplaceAll(entries);
        _viewCounts.Prefetch(entries.Select(e => e.Track.Id));
        QueueEntriesChanged?.Invoke(this, EventArgs.Empty);
    });

    // Records the play in the history and shows whether the new track is liked.
    private async Task OnTrackStartedAsync(Track? track)
    {
        if (track is null)
        {
            return;
        }

        try
        {
            IsLiked = await _library.IsLikedAsync(track.Id);
            await _library.AddToHistoryAsync(track, DateTimeOffset.UtcNow);
            LibraryChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ErrorText = Loc.Format(AppResources.Player_LibraryErrorFormat, ex.Message);
        }
    }

    private void OnPlayerStateChanged(object? sender, PlaybackState state) =>
        OnUi(() => IsPlaying = state is PlaybackState.Playing or PlaybackState.Loading);

    private void OnPlaybackFailed(object? sender, PlaybackErrorEventArgs e) => OnUi(() =>
    {
        // The UI shows a friendly line; the log keeps the real reason for debugging.
        System.Diagnostics.Debug.WriteLine($"[Player] Playback of {e.Track.Id} failed: {e.Error}");
        PlaybackErrorLog.Add(e.Track.Id, e.Error);

        // YouTube regularly changes its protection; until the YouTube library catches up some
        // tracks cannot be streamed. That is not the user's fault, so say it plainly.
        var reason = e.Error.Message.Contains("cipher", StringComparison.OrdinalIgnoreCase)
            ? AppResources.Player_YouTubeBlocked
            : AppResources.Player_TrackUnavailable;

        var message = e.SkippedToNext
            ? Loc.Format(AppResources.Player_TrackFailedSkippedFormat, e.Track.Title, reason)
            : Loc.Format(AppResources.Player_TrackFailedFormat, e.Track.Title, reason);

#if DEBUG
        // Developer builds also show the technical reason, so a failure can be understood
        // without digging through the log (on a phone there is often no log at hand).
        message += $" [{e.Error.Message}]";
#endif

        if (e.SkippedToNext)
        {
            ShowInfo(message);
        }
        else
        {
            ErrorText = message;
        }
    });

    private void OnRadioFailed(object? sender, Exception e) =>
        OnUi(() => ErrorText = Loc.Format(AppResources.Player_RadioFailedFormat, e.Message));

    private void OnProgressTick(object? sender, EventArgs e)
    {
        // The countdown on the sleep timer button.
        if (_sleepTimer.EndsAt is not null)
        {
            UpdateSleepTimerText();
        }

        if (_isSeeking || CurrentTrack is null)
        {
            return;
        }

        var duration = _player.Duration ?? CurrentTrack.Duration;
        DurationSeconds = Math.Max(1, duration.TotalSeconds);
        PositionSeconds = Math.Min(_player.Position.TotalSeconds, DurationSeconds);
        PositionText = TimeFormatter.Format(_player.Position);
        DurationText = TimeFormatter.Format(duration);

        // Inside a non-music part (talking, intro, credits): jump to where the music goes on.
        if (_skipper.GetSkipTarget(CurrentTrack.Id, _player.Position) is { } target)
        {
            _ = _player.SeekAsync(target);
            ShowInfo(AppResources.Skip_Done);
        }
    }

    private void OnUi(Action action)
    {
        if (_dispatcher.IsDispatchRequired)
        {
            _dispatcher.Dispatch(action);
        }
        else
        {
            action();
        }
    }
}
