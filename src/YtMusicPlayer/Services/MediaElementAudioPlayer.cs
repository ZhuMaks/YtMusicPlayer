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
public sealed class MediaElementAudioPlayer : IAudioPlayer
{
#if ANDROID
    private bool _queueCommandsInstalled;
#endif

    public MediaElementAudioPlayer()
    {
        View = new MediaElement
        {
            ShouldAutoPlay = true,
            ShouldShowPlaybackControls = false,
            WidthRequest = 1,
            HeightRequest = 1,
        };

        View.StateChanged += OnStateChanged;
        View.MediaEnded += OnMediaEnded;
        View.MediaFailed += OnMediaFailed;

#if ANDROID
        // A new handler (e.g. the window was recreated) comes with a new media session.
        View.HandlerChanged += (_, _) => _queueCommandsInstalled = false;
#endif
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

    public double Volume
    {
        get => View.Volume;
        set => View.Volume = value;
    }

    public Task PlayAsync(Track track, AudioStreamInfo stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(stream);

        return MainThread.InvokeOnMainThreadAsync(() =>
        {
            ErrorMessage = null;

            // Metadata is shown in system media controls (Android notification, Windows SMTC).
            View.MetadataTitle = track.Title;
            View.MetadataArtist = track.Artist;
            View.MetadataArtworkUrl = track.ThumbnailUrl ?? string.Empty;
            View.Source = MediaSource.FromUri(stream.Url);
            View.Play();

#if ANDROID
            // The session exists once the view is on screen; installed on the first track, kept after.
            _queueCommandsInstalled = _queueCommandsInstalled || MediaSessionQueueCommands.TryInstall(
                View,
                () => NextRequested?.Invoke(this, EventArgs.Empty),
                () => PreviousRequested?.Invoke(this, EventArgs.Empty));
#endif
        });
    }

    public void Pause() => MainThread.BeginInvokeOnMainThread(View.Pause);

    public void Resume() => MainThread.BeginInvokeOnMainThread(View.Play);

    public void Stop() => MainThread.BeginInvokeOnMainThread(View.Stop);

    public Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default) =>
        MainThread.InvokeOnMainThreadAsync(() => View.SeekTo(position, cancellationToken));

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
