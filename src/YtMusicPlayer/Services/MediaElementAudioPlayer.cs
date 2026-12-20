using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Services;

/// <summary>
/// <see cref="IAudioPlayer"/> built on the .NET MAUI Community Toolkit <see cref="MediaElement"/>
/// (ExoPlayer on Android, MediaPlayer on Windows).
/// </summary>
/// <remarks>
/// This is an Adapter: it converts the MediaElement API (a UI control) into our own
/// interface, so Core never knows which audio library is used.
/// MediaElement is a view and must live in the visual tree, so a page hosts <see cref="View"/>.
/// </remarks>
public sealed partial class MediaElementAudioPlayer : IAudioPlayer
{
    // The volume to apply on the main thread (see Volume), and whether an update is on its way.
    private float _targetVolume = 1;
    private int _volumeUpdateQueued;

#if ANDROID
    private bool _queueCommandsInstalled;
#endif

    // Where the track was when the old platform player went away (see OnHandlerChanging).
    private TimeSpan? _resumeAt;

    public MediaElementAudioPlayer()
    {
        View = new MediaElement
        {
            ShouldAutoPlay = false,
            ShouldShowPlaybackControls = false,
            WidthRequest = 1,
            HeightRequest = 1,
        };

        View.StateChanged += OnStateChanged;
        View.MediaEnded += OnMediaEnded;
        View.MediaFailed += OnMediaFailed;
        View.HandlerChanging += OnHandlerChanging;

#if ANDROID
        // A new handler (e.g. the window was recreated) comes with a new player and media session.
        View.HandlerChanged += (_, _) =>
        {
            _queueCommandsInstalled = false;
            View.Dispatcher.Dispatch(InstallQueueCommands);
        };
#endif
    }

    /// <summary>
    /// The layout that holds the player view once something plays.
    /// </summary>
    /// <remarks>
    /// The view goes into the page only at the first track: as soon as it has a handler, the
    /// toolkit starts its media service, and Android then showed an empty player card
    /// ("YtMusicPlayer is running", 00:00) right after launch, before anything played - a card
    /// that a Bluetooth device could also "resume" with a play command. After a language change
    /// the Shell builds a new home page, and a view already playing moves into it at once.
    /// </remarks>
    public Layout? Host
    {
        get => _host;
        set
        {
            _host = value;
            if (View.Parent is Layout oldParent && value is not null && !ReferenceEquals(oldParent, value))
            {
                // A view can have only one parent.
                oldParent.Remove(View);
                value.Add(View);
            }
        }
    }

    private Layout? _host;

    private void EnsureHosted()
    {
        if (View.Parent is null && _host is { } host)
        {
            host.Add(View);
        }
    }

    public event EventHandler<PlaybackState>? StateChanged;

    public event EventHandler? PlaybackEnded;

#if ANDROID
    // Raised by the buttons of the system media controls (see QueueCommandsPlayer).
    public event EventHandler? NextRequested;

    public event EventHandler? PreviousRequested;
#else
    // Only the Android build wires the system media controls to these; empty accessors avoid the
    // "event is never used" warning elsewhere.
    public event EventHandler? NextRequested
    {
        add { }
        remove { }
    }

    public event EventHandler? PreviousRequested
    {
        add { }
        remove { }
    }
#endif

    /// <summary>The underlying control; a page must add it to its layout once.</summary>
    public MediaElement View { get; }

    public PlaybackState State => Map(View.CurrentState);

    public string? ErrorMessage { get; private set; }

    public TimeSpan Position => View.Position;

    public TimeSpan? Duration => View.Duration > TimeSpan.Zero ? View.Duration : null;

    // Set from timers too (fades: up to ten times a second), and ExoPlayer may only be touched on
    // the main thread. That once made Android close the app as "not responding": every change was
    // its own message to the main thread, and each went round twice - the toolkit hands the volume
    // to ExoPlayer as a float, ExoPlayer reports it back, and the toolkit writes that float into
    // MediaElement.Volume, which differs from the double that was set, so it was applied again.
    // Now the value is rounded to a float first (the echo then changes nothing), an unchanged value
    // is skipped, and at most one update waits for the main thread - it takes the latest value.
    public double Volume
    {
        get => View.Volume;
        set
        {
            Interlocked.Exchange(ref _targetVolume, (float)Math.Clamp(value, 0, 1));
            if (MainThread.IsMainThread)
            {
                ApplyVolume();
            }
            else if (Interlocked.Exchange(ref _volumeUpdateQueued, 1) == 0)
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    Interlocked.Exchange(ref _volumeUpdateQueued, 0);
                    ApplyVolume();
                });
            }
        }
    }

    private void ApplyVolume()
    {
        var target = Volatile.Read(ref _targetVolume);
        if ((float)View.Volume != target)
        {
            View.Volume = target;
        }
    }

    public Task PlayAsync(Track track, AudioStreamInfo stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(stream);

        return MainThread.InvokeOnMainThreadAsync(() =>
        {
            EnsureHosted();
            ErrorMessage = null;

            // Metadata is shown in system media controls (Android notification, Windows SMTC).
            View.MetadataTitle = track.Title;
            View.MetadataArtist = track.Artist;
            View.MetadataArtworkUrl = WebArtwork(track);

            // Auto-play only for a source set here, on purpose (see OnHandlerChanging).
            _resumeAt = null;
            View.ShouldAutoPlay = true;
            // A downloaded track plays from its file (see OfflineFirstStreamResolver).
            View.Source = stream.Url.IsFile ? MediaSource.FromFile(stream.Url.LocalPath) : MediaSource.FromUri(stream.Url);
            View.Play();
            InstallQueueCommands();
        });
    }

    public void Pause() => MainThread.BeginInvokeOnMainThread(View.Pause);

    public void Resume() => MainThread.BeginInvokeOnMainThread(async () =>
    {
        InstallQueueCommands();
        View.Play();

        // After the window was recreated the new player starts the track from the beginning.
        if (_resumeAt is { } position)
        {
            _resumeAt = null;
            await View.SeekTo(position, CancellationToken.None);
        }
    });

    public void Stop() => MainThread.BeginInvokeOnMainThread(View.Stop);

    public Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default) =>
        MainThread.InvokeOnMainThreadAsync(() => View.SeekTo(position, cancellationToken));

    /// <remarks>
    /// When Android closes the window but keeps the app running, the next start builds a new window,
    /// and the view gets a new handler with a new platform player. That player loads the old Source
    /// again; with auto-play still on it would suddenly start the old track - at full volume, while
    /// the user only opened the app. So the new player only loads the track, paused, and Resume
    /// continues where the old one stopped.
    /// </remarks>
    private void OnHandlerChanging(object? sender, HandlerChangingEventArgs e)
    {
        if (e.OldHandler is not null && View.Source is not null)
        {
            _resumeAt = View.Position;
        }

        View.ShouldAutoPlay = false;
    }

    // A partial method with no body is removed by the compiler together with its calls,
    // so on Windows (no media session to set up) the calls simply disappear.
    partial void InstallQueueCommands();

#if ANDROID
    // The session exists once the view is on screen; installed once per player, kept after.
    partial void InstallQueueCommands()
    {
        _queueCommandsInstalled = _queueCommandsInstalled || MediaSessionQueueCommands.TryInstall(
            View,
            () => NextRequested?.Invoke(this, EventArgs.Empty),
            () => PreviousRequested?.Invoke(this, EventArgs.Empty));
    }
#endif

    // The notification loads the cover over HTTP; a downloaded track's cover is a local file.
    internal static string WebArtwork(Track track) =>
        Uri.TryCreate(track.ThumbnailUrl, UriKind.Absolute, out var uri) && !uri.IsFile
            ? uri.AbsoluteUri
            : $"https://i.ytimg.com/vi/{track.Id}/mqdefault.jpg";

    private static PlaybackState Map(MediaElementState state) => state switch
    {
        MediaElementState.Opening or MediaElementState.Buffering => PlaybackState.Loading,
        MediaElementState.Playing => PlaybackState.Playing,
        MediaElementState.Paused => PlaybackState.Paused,
        MediaElementState.Failed => PlaybackState.Failed,
        _ => PlaybackState.Stopped,
    };

    private void OnStateChanged(object? sender, MediaStateChangedEventArgs e) =>
        StateChanged?.Invoke(this, Map(e.NewState));

    // The state change only says "Failed"; the reason (codec, HTTP error, ...) is only here.
    private void OnMediaFailed(object? sender, MediaFailedEventArgs e)
    {
        ErrorMessage = e.ErrorMessage;
        System.Diagnostics.Debug.WriteLine($"[Player] MediaElement failed: {e.ErrorMessage}");
    }

    private void OnMediaEnded(object? sender, EventArgs e) =>
        PlaybackEnded?.Invoke(this, EventArgs.Empty);
}
