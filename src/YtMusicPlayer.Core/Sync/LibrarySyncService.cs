using System.Text.Json;
using YtMusicPlayer.Core.Abstractions;

namespace YtMusicPlayer.Core.Sync;

/// <summary>What the sync is doing right now.</summary>
public enum LibrarySyncState
{
    /// <summary>Not signed in (or sign-in is not configured): nothing to sync with.</summary>
    Off,

    Syncing,

    UpToDate,

    Failed,
}

/// <summary>
/// Keeps the library the same on all of the user's devices through one file in their cloud account.
/// </summary>
/// <remarks>
/// <para>One sync, per cloud file: download it if it changed → merge it into the local database →
/// upload the result if it differs from the cloud copy. Files changed neither here nor in the cloud
/// are skipped. Every device works with its local database and only exchanges data in the
/// background, so the app also works offline.</para>
/// <para>If two devices sync at the same moment, one upload overwrites the other. Nothing is lost:
/// the overwritten device still has its changes locally and merges them in on its next sync.</para>
/// <para>When: at start, after sign-in, a few seconds after a change (several quick changes are
/// combined into one sync, "debounce"), every few minutes, and when the app asks (e.g. on resume).</para>
/// </remarks>
public sealed class LibrarySyncService : IDisposable
{
    private static readonly TimeSpan s_debounceDelay = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan s_periodicInterval = TimeSpan.FromMinutes(5);

    private readonly IAuthService _auth;
    private readonly ILibrarySyncRepository _repository;
    private readonly IRemoteLibraryStore _remote;
    private readonly ILibraryChangeNotifier _changes;
    private readonly TimeProvider _time;

    // One sync at a time; callers that come during a sync wait and then run their own.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Lock _timerLock = new();

    private ITimer? _debounce;
    private ITimer? _periodic;
    private bool _started;
    private bool _disposed;

    public LibrarySyncService(IAuthService auth, ILibrarySyncRepository repository, IRemoteLibraryStore remote, ILibraryChangeNotifier changes, TimeProvider time)
    {
        _auth = auth;
        _repository = repository;
        _remote = remote;
        _changes = changes;
        _time = time;
    }

    /// <summary>Raised when <see cref="State"/> changes. May be raised on a background thread.</summary>
    public event EventHandler? StateChanged;

    /// <summary>Raised when a sync brought changes from another device into the local library (background thread).</summary>
    public event EventHandler? LibraryUpdated;

    public LibrarySyncState State { get; private set; }

    /// <summary>Why the last sync failed (when <see cref="State"/> is <see cref="LibrarySyncState.Failed"/>).</summary>
    public LibrarySyncError? LastError { get; private set; }

    /// <summary>Technical description of the last failure.</summary>
    public string? LastErrorMessage { get; private set; }

    /// <summary>When the library was last synced successfully.</summary>
    public DateTimeOffset? LastSyncedAt { get; private set; }

    /// <summary>Starts automatic syncing and runs the first sync in the background.</summary>
    public void Start()
    {
        lock (_timerLock)
        {
            if (_started || _disposed)
            {
                return;
            }

            _started = true;
            _periodic = _time.CreateTimer(_ => RunInBackground(), null, s_periodicInterval, s_periodicInterval);
        }

        _auth.SignInStateChanged += OnSignInStateChanged;
        _changes.Changed += OnLibraryChanged;
        RunInBackground();
    }

    /// <summary>Syncs a few seconds from now; more requests in the meantime are combined into one sync.</summary>
    public void RequestSync()
    {
        lock (_timerLock)
        {
            if (_disposed)
            {
                return;
            }

            _debounce ??= _time.CreateTimer(_ => RunInBackground(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _debounce.Change(s_debounceDelay, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Syncs now. Never throws: the outcome is in <see cref="State"/> and <see cref="LastError"/>.</summary>
    public async Task SyncAsync(CancellationToken cancellationToken = default)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _shutdown.Token);
        try
        {
            await _gate.WaitAsync(cancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            await SyncCoreAsync(cancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // The app is closing (or the caller gave up): not an error.
        }
        catch (OperationCanceledException ex)
        {
            // HttpClient reports its timeout as a cancellation nobody asked for.
            Fail(LibrarySyncError.Network, ex.Message);
        }
        catch (LibrarySyncException ex)
        {
            Fail(ex.Error, ex.Message);
        }
        catch (HttpRequestException ex)
        {
            Fail(LibrarySyncError.Network, ex.Message);
        }
        catch (Exception ex)
        {
            // A failed token refresh signs the user out; then there is simply nothing to sync with.
            if (!_auth.IsSignedIn)
            {
                SetState(LibrarySyncState.Off);
            }
            else
            {
                Fail(LibrarySyncError.Other, ex.Message);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        lock (_timerLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _debounce?.Dispose();
            _periodic?.Dispose();
        }

        _auth.SignInStateChanged -= OnSignInStateChanged;
        _changes.Changed -= OnLibraryChanged;
        _shutdown.Cancel();
        _shutdown.Dispose();
        _gate.Dispose();
    }

    private async Task SyncCoreAsync(CancellationToken cancellationToken)
    {
        // The account page restores the saved session only when it is opened; sync can't wait for that.
        if (!_auth.IsConfigured || (!_auth.IsSignedIn && !await _auth.TryRestoreSessionAsync(cancellationToken).ConfigureAwait(false)))
        {
            SetState(LibrarySyncState.Off);
            return;
        }

        SetState(LibrarySyncState.Syncing);

        // File versions are remembered per account: another account has other files.
        var account = _auth.CurrentUser?.Id ?? string.Empty;
        var states = await _repository.GetFileStatesAsync(account, cancellationToken).ConfigureAwait(false);
        var remoteFiles = (await _remote.ListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(f => f.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Version, StringComparer.Ordinal);

        var localChanged = await SyncLibraryFileAsync(account, states, remoteFiles, cancellationToken).ConfigureAwait(false);
        localChanged |= await SyncHistoryAsync(account, states, remoteFiles, cancellationToken).ConfigureAwait(false);

        LastSyncedAt = _time.GetUtcNow();
        SetState(LibrarySyncState.UpToDate);

        if (localChanged)
        {
            LibraryUpdated?.Invoke(this, EventArgs.Empty);
        }
    }

    // Likes, playlists, deletions: download if the cloud file changed, merge, upload if the result differs from the cloud.
    private async Task<bool> SyncLibraryFileAsync(
        string account,
        IReadOnlyDictionary<string, SyncFileState> states,
        Dictionary<string, long> remoteFiles,
        CancellationToken cancellationToken)
    {
        const string name = SyncFiles.Library;
        long? remoteVersion = remoteFiles.TryGetValue(name, out var version) ? version : null;
        states.TryGetValue(name, out var state);

        // Unchanged since the last sync: the cloud still holds what was synced then.
        var cloudFingerprint = remoteVersion is not null && state is not null && state.RemoteVersion == remoteVersion
            ? state.Fingerprint
            : null;

        var localChanged = false;
        if (remoteVersion is not null && cloudFingerprint is null)
        {
            var remote = ReadLibrary(await _remote.DownloadAsync(name, cancellationToken).ConfigureAwait(false));
            if (remote is not null)
            {
                localChanged = await _repository.MergeAsync(remote, cancellationToken).ConfigureAwait(false);
                cloudFingerprint = LibrarySnapshotSerializer.Fingerprint(LibrarySnapshotSerializer.ToJson(remote));
            }
        }

        // After the merge the local library contains both sides.
        var json = LibrarySnapshotSerializer.ToJson(await _repository.ExportAsync(cancellationToken).ConfigureAwait(false));
        var fingerprint = LibrarySnapshotSerializer.Fingerprint(json);
        var newVersion = remoteVersion ?? 0;
        if (fingerprint != cloudFingerprint)
        {
            newVersion = await _remote.UploadAsync(name, LibrarySnapshotSerializer.Compress(json), cancellationToken).ConfigureAwait(false);
        }

        await SaveStateAsync(account, state, new SyncFileState(name, newVersion, fingerprint), cancellationToken).ConfigureAwait(false);
        return localChanged;
    }

    // One file per month. A month is touched only if its cloud version or its local play count changed,
    // so a normal sync transfers just the current month.
    private async Task<bool> SyncHistoryAsync(
        string account,
        IReadOnlyDictionary<string, SyncFileState> states,
        Dictionary<string, long> remoteFiles,
        CancellationToken cancellationToken)
    {
        var localCounts = await _repository.GetHistoryMonthCountsAsync(cancellationToken).ConfigureAwait(false);
        var months = localCounts.Keys
            .Concat(remoteFiles.Keys.Select(SyncFiles.MonthOfHistoryFile).OfType<string>())
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        var localChanged = false;
        foreach (var month in months)
        {
            var name = SyncFiles.HistoryMonth(month);
            long? remoteVersion = remoteFiles.TryGetValue(name, out var version) ? version : null;
            states.TryGetValue(name, out var state);
            var count = localCounts.GetValueOrDefault(month);

            var remoteChanged = remoteVersion is not null && state?.RemoteVersion != remoteVersion;
            var countChanged = state?.Fingerprint != CountText(count);
            if (remoteVersion is not null && !remoteChanged && !countChanged)
            {
                continue;
            }

            string? cloudJson = null;
            if (remoteChanged)
            {
                var remote = ReadHistory(await _remote.DownloadAsync(name, cancellationToken).ConfigureAwait(false));
                if (remote is not null)
                {
                    var added = await _repository.MergeHistoryMonthAsync(remote, cancellationToken).ConfigureAwait(false);
                    count += added;
                    localChanged |= added > 0;
                    cloudJson = LibrarySnapshotSerializer.ToJson(remote);
                }
            }

            // Plays are only added, so the local month now contains the cloud one; upload if it has more.
            var json = LibrarySnapshotSerializer.ToJson(await _repository.ExportHistoryMonthAsync(month, cancellationToken).ConfigureAwait(false));
            var newVersion = remoteVersion ?? 0;
            if (json != cloudJson)
            {
                newVersion = await _remote.UploadAsync(name, LibrarySnapshotSerializer.Compress(json), cancellationToken).ConfigureAwait(false);
            }

            await SaveStateAsync(account, state, new SyncFileState(name, newVersion, CountText(count)), cancellationToken).ConfigureAwait(false);
        }

        return localChanged;
    }

    private Task SaveStateAsync(string account, SyncFileState? previous, SyncFileState current, CancellationToken cancellationToken) =>
        current == previous ? Task.CompletedTask : _repository.SaveFileStateAsync(account, current, cancellationToken);

    private static string CountText(int count) => count.ToString(System.Globalization.CultureInfo.InvariantCulture);

    // A damaged cloud file is replaced by the local data (null = "no usable file").
    // A file from a newer app version throws instead: overwriting it would lose data that version knows about.
    private static LibrarySnapshot? ReadLibrary(byte[]? content)
    {
        try
        {
            return content is null ? null : LibrarySnapshotSerializer.FromJson(LibrarySnapshotSerializer.Decompress(content));
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            return null;
        }
    }

    private static HistoryMonthSnapshot? ReadHistory(byte[]? content)
    {
        try
        {
            return content is null ? null : LibrarySnapshotSerializer.HistoryFromJson(LibrarySnapshotSerializer.Decompress(content));
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            return null;
        }
    }

    private void OnSignInStateChanged(object? sender, EventArgs e)
    {
        if (_auth.IsSignedIn)
        {
            RunInBackground();
        }
        else
        {
            SetState(LibrarySyncState.Off);
        }
    }

    private void OnLibraryChanged(object? sender, EventArgs e) => RequestSync();

    // On a worker thread from the first line: a sync starts by reading the whole library from the
    // database (synchronously), which must not happen on the UI thread while the app starts.
    private void RunInBackground() => _ = Task.Run(RunSafelyAsync);

    private async Task RunSafelyAsync()
    {
        try
        {
            await SyncAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // A timer fired while the app was closing.
        }
    }

    private void Fail(LibrarySyncError error, string message)
    {
        LastErrorMessage = message;
        SetState(LibrarySyncState.Failed, error);
    }

    private void SetState(LibrarySyncState state, LibrarySyncError? error = null)
    {
        LastError = error;
        if (state != LibrarySyncState.Failed)
        {
            LastErrorMessage = null;
        }

        State = state;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
