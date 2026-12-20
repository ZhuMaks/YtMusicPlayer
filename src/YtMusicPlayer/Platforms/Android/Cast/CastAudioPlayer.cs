using Android.Gms.Cast;
using Android.Gms.Cast.Framework;
using Android.Gms.Cast.Framework.Media;
using Android.Gms.Common.Images;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Services;
using YtMusicPlayer.YouTube;

namespace YtMusicPlayer.Cast;

/// <summary>
/// The app's audio output on Android: the phone's own player, or a cast device while one is
/// connected. Everything above it (queue, autoplay, the screens) works the same either way.
/// </summary>
/// <remarks>
/// - Without a cast session every call goes straight to <see cref="MediaElementAudioPlayer"/>,
///   exactly as before casting existed.
/// - When a session starts, the current track moves to the TV at the same position, and the phone
///   pauses. The TV plays the stream URL itself (the Default Media Receiver), the phone stays the
///   remote: when a track ends there, the queue on the phone sends the next one.
/// - When the session ends, the track stays paused where the TV stopped, and Play continues on
///   the phone from there.
/// - A downloaded track is sent as its web stream: the TV cannot open the phone's files.
/// - The app's volume (including the levelling between tracks) stays on the phone; the TV's volume
///   is the TV's.
/// </remarks>
public sealed class CastAudioPlayer : IAudioPlayer
{
    private readonly MediaElementAudioPlayer _local;
    private readonly CastController _cast;
    private readonly YoutubeExplodeStreamResolver _web;
    private readonly StatusCallback _callback;
    private readonly ProgressListener _progress;

    private RemoteMediaClient? _remote;
    private Track? _track;
    private AudioStreamInfo? _stream;

    // What the phone's own player holds, to continue there after casting.
    private string? _localTrackId;
    private TimeSpan? _localResumeAt;

    private PlaybackState _remoteState = PlaybackState.Stopped;
    private string? _remoteError;
    private TimeSpan _remotePosition;
    private TimeSpan? _remoteDuration;
    private DateTime _remotePositionAt;
    private bool _endReported;

    public CastAudioPlayer(MediaElementAudioPlayer local, CastController cast, YoutubeExplodeStreamResolver web)
    {
        _local = local;
        _cast = cast;
        _web = web;
        _callback = new StatusCallback(OnRemoteStatus);
        _progress = new ProgressListener(OnRemoteProgress);

        _local.StateChanged += (_, state) =>
        {
            if (!IsCasting)
            {
                StateChanged?.Invoke(this, state);
            }
        };
        _local.PlaybackEnded += (_, _) =>
        {
            if (!IsCasting)
            {
                PlaybackEnded?.Invoke(this, EventArgs.Empty);
            }
        };
        _local.NextRequested += (s, e) => NextRequested?.Invoke(this, e);
        _local.PreviousRequested += (s, e) => PreviousRequested?.Invoke(this, e);
        _cast.SessionChanged += OnSessionChanged;
    }

    /// <summary>The phone's own player (it also needs a place in a page, see HomePage).</summary>
    public MediaElementAudioPlayer Local => _local;

    public event EventHandler<PlaybackState>? StateChanged;

    public event EventHandler? PlaybackEnded;

    public event EventHandler? NextRequested;

    public event EventHandler? PreviousRequested;

    private bool IsCasting => _remote is not null;

    public PlaybackState State => IsCasting ? _remoteState : _local.State;

    public string? ErrorMessage => IsCasting ? _remoteError : _local.ErrorMessage;

    public TimeSpan Position
    {
        get
        {
            if (!IsCasting)
            {
                return _local.Position;
            }

            // The TV reports its position twice a second; in between it moves on by itself.
            var position = _remotePosition;
            if (_remoteState == PlaybackState.Playing)
            {
                position += DateTime.UtcNow - _remotePositionAt;
            }

            return _remoteDuration is { } duration && position > duration ? duration : position;
        }
    }

    public TimeSpan? Duration => IsCasting ? _remoteDuration : _local.Duration;

    public double Volume
    {
        get => _local.Volume;
        set => _local.Volume = value;
    }

    public async Task PlayAsync(Track track, AudioStreamInfo stream, CancellationToken cancellationToken = default)
    {
        _track = track;
        _stream = stream;
        if (IsCasting)
        {
            await LoadRemoteAsync(track, stream, TimeSpan.Zero, autoplay: true, cancellationToken);
            return;
        }

        _localResumeAt = null;
        _localTrackId = track.Id;
        await _local.PlayAsync(track, stream, cancellationToken);
    }

    public void Pause()
    {
        if (IsCasting)
        {
            MainThread.BeginInvokeOnMainThread(() => _remote?.Pause());
        }
        else
        {
            _local.Pause();
        }
    }

    public void Resume()
    {
        if (IsCasting)
        {
            MainThread.BeginInvokeOnMainThread(() => _remote?.Play());
            return;
        }

        // Back from casting: continue on the phone where the TV stopped.
        if (_localResumeAt is { } position && _track is { } track && _stream is { } stream)
        {
            _localResumeAt = null;
            _ = ResumeLocallyAsync(track, stream, position);
            return;
        }

        _local.Resume();
    }

    public void Stop()
    {
        if (IsCasting)
        {
            MainThread.BeginInvokeOnMainThread(() => _remote?.Stop());
        }

        _local.Stop();
    }

    public Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default)
    {
        if (!IsCasting)
        {
            if (_localResumeAt is not null)
            {
                // Not playing on the phone yet: Play will start there.
                _localResumeAt = position;
                return Task.CompletedTask;
            }

            return _local.SeekAsync(position, cancellationToken);
        }

        return MainThread.InvokeOnMainThreadAsync(() =>
        {
            _remotePosition = position;
            _remotePositionAt = DateTime.UtcNow;
            _remote?.Seek(new MediaSeekOptions.Builder().SetPosition((long)position.TotalMilliseconds).Build());
        });
    }

    private async Task ResumeLocallyAsync(Track track, AudioStreamInfo stream, TimeSpan position)
    {
        try
        {
            if (_localTrackId == track.Id)
            {
                _local.Resume();
            }
            else
            {
                _localTrackId = track.Id;
                await _local.PlayAsync(track, stream);
            }

            if (position > TimeSpan.FromSeconds(1))
            {
                await _local.SeekAsync(position);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Cast] Continuing on the phone failed: {ex}");
        }
    }

    private void OnSessionChanged(object? sender, CastSession? session)
    {
        if (session?.RemoteMediaClient is { } remote)
        {
            StartCasting(remote);
        }
        else if (_remote is not null)
        {
            StopCasting();
        }
    }

    private void StartCasting(RemoteMediaClient remote)
    {
        var wasPlaying = _local.State is PlaybackState.Playing or PlaybackState.Loading;
        var position = _local.Position;

        if (_remote is not null)
        {
            Detach(_remote);
        }

        _remote = remote;
        remote.RegisterCallback(_callback);
        remote.AddProgressListener(_progress, 500);
        _remoteState = PlaybackState.Stopped;
        _remoteError = null;

        // Whatever plays moves to the TV; the phone goes quiet.
        if (_track is { } track && _stream is { } stream && _local.State != PlaybackState.Stopped)
        {
            _local.Pause();
            _ = LoadRemoteAsync(track, stream, position, wasPlaying, CancellationToken.None);
        }
        else
        {
            StateChanged?.Invoke(this, _remoteState);
        }
    }

    private void StopCasting()
    {
        var position = Position;
        Detach(_remote!);
        _remote = null;

        if (_track is not null)
        {
            _localResumeAt = position;
            StateChanged?.Invoke(this, PlaybackState.Paused);
        }
    }

    private void Detach(RemoteMediaClient remote)
    {
        try
        {
            remote.UnregisterCallback(_callback);
            remote.RemoveProgressListener(_progress);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Cast] Detaching failed: {ex.Message}");
        }
    }

    private async Task LoadRemoteAsync(Track track, AudioStreamInfo stream, TimeSpan position, bool autoplay, CancellationToken cancellationToken)
    {
        try
        {
            _remoteState = PlaybackState.Loading;
            _remoteError = null;
            _endReported = false;
            StateChanged?.Invoke(this, _remoteState);

            // The TV cannot open the phone's files: a downloaded track goes as its web stream.
            if (stream.Url.IsFile)
            {
                stream = await _web.ResolveAsync(track.Id, cancellationToken);
            }

            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                var metadata = new MediaMetadata(MediaMetadata.MediaTypeMusicTrack);
                metadata.PutString(MediaMetadata.KeyTitle, track.Title);
                metadata.PutString(MediaMetadata.KeyArtist, track.Artist);
                metadata.AddImage(new WebImage(Android.Net.Uri.Parse(MediaElementAudioPlayer.WebArtwork(track))!));

                var info = new MediaInfo.Builder(stream.Url.AbsoluteUri)
                    .SetStreamType(MediaInfo.StreamTypeBuffered)
                    .SetContentType(ContentType(stream))
                    .SetMetadata(metadata)
                    .Build();

                var request = new MediaLoadRequestData.Builder()
                    .SetMediaInfo(info)
                    .SetAutoplay(Java.Lang.Boolean.ValueOf(autoplay))
                    .SetCurrentTime((long)position.TotalMilliseconds)
                    .Build();

                _remotePosition = position;
                _remotePositionAt = DateTime.UtcNow;
                _remoteDuration = track.Duration;
                _remote?.Load(request);
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _remoteError = ex.Message;
            _remoteState = PlaybackState.Failed;
            StateChanged?.Invoke(this, _remoteState);
        }
    }

    private static string ContentType(AudioStreamInfo stream) => stream.Container.ToLowerInvariant() switch
    {
        "webm" => "audio/webm",
        "mp4" or "m4a" => "audio/mp4",
        var other => "audio/" + other,
    };

    // Main thread (the Cast SDK calls back there).
    private void OnRemoteStatus()
    {
        if (_remote is not { } remote)
        {
            return;
        }

        var state = remote.PlayerState switch
        {
            MediaStatus.PlayerStatePlaying => PlaybackState.Playing,
            MediaStatus.PlayerStatePaused => PlaybackState.Paused,
            MediaStatus.PlayerStateBuffering or MediaStatus.PlayerStateLoading => PlaybackState.Loading,
            _ => remote.IdleReason == MediaStatus.IdleReasonError ? PlaybackState.Failed : PlaybackState.Stopped,
        };

        if (state == PlaybackState.Failed)
        {
            _remoteError = "The cast device could not play the track.";
        }

        var ended = remote.PlayerState == MediaStatus.PlayerStateIdle && remote.IdleReason == MediaStatus.IdleReasonFinished;
        if (state != _remoteState)
        {
            _remoteState = state;
            StateChanged?.Invoke(this, state);
        }

        if (ended && !_endReported)
        {
            _endReported = true;
            PlaybackEnded?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnRemoteProgress(long progressMs, long durationMs)
    {
        _remotePosition = TimeSpan.FromMilliseconds(progressMs);
        _remotePositionAt = DateTime.UtcNow;
        if (durationMs > 0)
        {
            _remoteDuration = TimeSpan.FromMilliseconds(durationMs);
        }
    }

    private sealed class StatusCallback(Action onStatus) : RemoteMediaClient.Callback
    {
        public override void OnStatusUpdated() => onStatus();
    }

    private sealed class ProgressListener(Action<long, long> onProgress) : Java.Lang.Object, RemoteMediaClient.IProgressListener
    {
        public void OnProgressUpdated(long progressMs, long durationMs) => onProgress(progressMs, durationMs);
    }
}
