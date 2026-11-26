using Windows.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage.Streams;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Services;

/// <summary>
/// <see cref="IAudioPlayer"/> for Windows built on <see cref="MediaPlayer"/> from Windows.Media.Playback.
/// </summary>
/// <remarks>
/// Unlike MediaElement this needs no control in the visual tree, and it integrates with
/// System Media Transport Controls (media keys, Windows volume flyout) out of the box.
/// Files under Platforms/Windows are compiled only for the Windows target.
/// </remarks>
public sealed class WindowsAudioPlayer : IAudioPlayer, IDisposable
{
    private readonly MediaPlayer _player = new() { AudioCategory = MediaPlayerAudioCategory.Media };
    private bool _failed;

    // MediaPlayer can still raise events while the app shuts down; after Dispose they are ignored,
    // otherwise they would be dispatched to an already closed window (COMException on exit).
    private volatile bool _disposed;

    public WindowsAudioPlayer()
    {
        _player.PlaybackSession.PlaybackStateChanged += OnPlaybackStateChanged;
        _player.MediaEnded += OnMediaEnded;
        _player.MediaFailed += OnMediaFailed;

        // MediaPlayer handles play/pause in System Media Transport Controls by itself.
        // Next/previous need the queue, so they are forwarded to PlayerService via events.
        var commands = _player.CommandManager;
        commands.NextBehavior.EnablingRule = MediaCommandEnablingRule.Always;
        commands.PreviousBehavior.EnablingRule = MediaCommandEnablingRule.Always;
        commands.NextReceived += OnNextReceived;
        commands.PreviousReceived += OnPreviousReceived;
    }

    public event EventHandler<PlaybackState>? StateChanged;

    public event EventHandler? PlaybackEnded;

    public event EventHandler? NextRequested;

    public event EventHandler? PreviousRequested;

    public string? ErrorMessage { get; private set; }

    public PlaybackState State => _failed ? PlaybackState.Failed : _player.PlaybackSession.PlaybackState switch
    {
        MediaPlaybackState.Opening or MediaPlaybackState.Buffering => PlaybackState.Loading,
        MediaPlaybackState.Playing => PlaybackState.Playing,
        MediaPlaybackState.Paused => PlaybackState.Paused,
        _ => PlaybackState.Stopped,
    };

    public TimeSpan Position => _player.PlaybackSession.Position;

    public TimeSpan? Duration
    {
        get
        {
            var duration = _player.PlaybackSession.NaturalDuration;
            return duration > TimeSpan.Zero ? duration : null;
        }
    }

    public double Volume
    {
        get => _player.Volume;
        set => _player.Volume = value;
    }

    public Task PlayAsync(Track track, AudioStreamInfo stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(stream);

        var item = new MediaPlaybackItem(MediaSource.CreateFromUri(stream.Url));

        // Shown in the Windows media flyout and on the lock screen.
        var display = item.GetDisplayProperties();
        display.Type = MediaPlaybackType.Music;
        display.MusicProperties.Title = track.Title;
        display.MusicProperties.Artist = track.Artist;
        // A downloaded track's cover is a local file, which this API cannot open: the web picture then.
        if (Uri.TryCreate(track.ThumbnailUrl, UriKind.Absolute, out var cover) && !cover.IsFile)
        {
            display.Thumbnail = RandomAccessStreamReference.CreateFromUri(cover);
        }

        item.ApplyDisplayProperties(display);

        _failed = false;
        ErrorMessage = null;
        _player.Source = item;
        _player.Play();
        return Task.CompletedTask;
    }

    public void Pause() => _player.Pause();

    public void Resume() => _player.Play();

    public void Stop()
    {
        _player.Pause();
        _player.Source = null;
    }

    public Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default)
    {
        _player.PlaybackSession.Position = position;
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _player.Pause();
        _player.Source = null;
        _player.PlaybackSession.PlaybackStateChanged -= OnPlaybackStateChanged;
        _player.MediaEnded -= OnMediaEnded;
        _player.MediaFailed -= OnMediaFailed;
        _player.CommandManager.NextReceived -= OnNextReceived;
        _player.CommandManager.PreviousReceived -= OnPreviousReceived;
        _player.Dispose();
    }

    // MediaPlayer raises events on background threads; the rest of the app expects the UI thread.
    private void OnPlaybackStateChanged(MediaPlaybackSession sender, object args) =>
        OnUi(() => StateChanged?.Invoke(this, State));

    private void OnMediaEnded(MediaPlayer sender, object args) =>
        OnUi(() => PlaybackEnded?.Invoke(this, EventArgs.Empty));

    private void OnNextReceived(MediaPlaybackCommandManager sender, MediaPlaybackCommandManagerNextReceivedEventArgs args)
    {
        args.Handled = true;
        OnUi(() => NextRequested?.Invoke(this, EventArgs.Empty));
    }

    private void OnPreviousReceived(MediaPlaybackCommandManager sender, MediaPlaybackCommandManagerPreviousReceivedEventArgs args)
    {
        args.Handled = true;
        OnUi(() => PreviousRequested?.Invoke(this, EventArgs.Empty));
    }

    private void OnMediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args) =>
        OnUi(() =>
        {
            _failed = true;
            ErrorMessage = $"{args.Error}: {args.ErrorMessage}";
            StateChanged?.Invoke(this, PlaybackState.Failed);
        });

    // Checked twice: before dispatching and again on the UI thread, where Dispose may have run meanwhile.
    private void OnUi(Action action)
    {
        if (_disposed)
        {
            return;
        }

        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!_disposed)
            {
                action();
            }
        });
    }
}
