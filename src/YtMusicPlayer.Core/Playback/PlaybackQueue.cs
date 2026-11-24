using System.Diagnostics.CodeAnalysis;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Playback;

/// <summary>
/// The list of tracks to play and the logic of moving through it:
/// next / previous, shuffle and repeat.
/// </summary>
/// <remarks>
/// The queue never reorders <see cref="Tracks"/> itself. Shuffle only changes
/// <c>_order</c> - a list of indexes into <see cref="Tracks"/> - so turning shuffle
/// off restores the original order exactly.
/// </remarks>
[SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "\"Queue\" is the domain term for the list of upcoming tracks, as in Spotify / YouTube Music.")]
public sealed class PlaybackQueue
{
    private readonly List<Track> _tracks = [];
    private readonly Random _random;

    // Play order: indexes into _tracks. Natural order is 0, 1, 2, ...
    private List<int> _order = [];

    // Position inside _order (not inside _tracks). -1 means "nothing selected".
    private int _position = -1;

    /// <summary>Creates an empty queue.</summary>
    /// <param name="random">Random source for shuffle. Pass a seeded instance in tests.</param>
    public PlaybackQueue(Random? random = null)
    {
        _random = random ?? Random.Shared;
    }

    /// <summary>Raised when <see cref="Current"/> changes.</summary>
    public event EventHandler<Track?>? CurrentChanged;

    /// <summary>Raised when the content or order of the queue changes (for the "Up next" list).</summary>
    public event EventHandler? Changed;

    /// <summary>All tracks in their original order.</summary>
    public IReadOnlyList<Track> Tracks => _tracks;

    /// <summary>The track that is currently selected, or <c>null</c>.</summary>
    public Track? Current => _position >= 0 && _position < _order.Count
        ? _tracks[_order[_position]]
        : null;

    /// <summary>Whether shuffle is turned on.</summary>
    public bool IsShuffled { get; private set; }

    /// <summary>Repeat behaviour.</summary>
    public RepeatMode RepeatMode { get; set; } = RepeatMode.Off;

    /// <summary>Tracks that will play after the current one, in play order.</summary>
    public IReadOnlyList<Track> Upcoming => _position < 0
        ? []
        : _order.Skip(_position + 1).Select(i => _tracks[i]).ToList();

    /// <summary>
    /// Jumps <paramref name="upcomingIndex"/> + 1 tracks forward
    /// (index into <see cref="Upcoming"/>, so 0 = the next track).
    /// </summary>
    public Track? JumpToUpcoming(int upcomingIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(upcomingIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(upcomingIndex, _order.Count - _position - 1);

        SetPosition(_position + 1 + upcomingIndex);
        Changed?.Invoke(this, EventArgs.Empty);
        return Current;
    }

    /// <summary>Adds tracks to the end of the queue, skipping ones that are already in it.</summary>
    /// <returns>How many tracks were added.</returns>
    public int EnqueueRange(IEnumerable<Track> tracks)
    {
        ArgumentNullException.ThrowIfNull(tracks);

        var known = new HashSet<string>(_tracks.Select(t => t.Id), StringComparer.Ordinal);
        var added = 0;
        foreach (var track in tracks)
        {
            if (known.Add(track.Id))
            {
                _tracks.Add(track);
                _order.Add(_tracks.Count - 1);
                added++;
            }
        }

        if (added > 0)
        {
            if (_position < 0)
            {
                SetPosition(0);
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }

        return added;
    }

    /// <summary>Replaces the queue with <paramref name="tracks"/> and selects one of them.</summary>
    /// <param name="tracks">Tracks to play.</param>
    /// <param name="startIndex">Index (in <paramref name="tracks"/>) of the track to start with.</param>
    public void Load(IEnumerable<Track> tracks, int startIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(tracks);

        _tracks.Clear();
        _tracks.AddRange(tracks);

        if (_tracks.Count == 0)
        {
            _order = [];
            SetPosition(-1);
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(startIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(startIndex, _tracks.Count);

        _order = CreateOrder(startIndex);
        SetPosition(_order.IndexOf(startIndex));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Adds a track to the end of the queue.</summary>
    public void Enqueue(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);

        _tracks.Add(track);
        _order.Add(_tracks.Count - 1);

        if (_position < 0)
        {
            SetPosition(0);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Moves to the next track.</summary>
    /// <param name="userInitiated">
    /// <c>true</c> when the user pressed "Next"; <c>false</c> when the previous track
    /// simply ended. With <see cref="RepeatMode.One"/> only the automatic case repeats.
    /// </param>
    /// <returns>The new current track, or <c>null</c> when the queue has ended.</returns>
    public Track? MoveNext(bool userInitiated = true)
    {
        if (_order.Count == 0)
        {
            return null;
        }

        if (RepeatMode == RepeatMode.One && !userInitiated)
        {
            return Current;
        }

        if (_position + 1 < _order.Count)
        {
            SetPosition(_position + 1);
            return Current;
        }

        // We are on the last track.
        if (RepeatMode == RepeatMode.Off)
        {
            return null;
        }

        SetPosition(0);
        return Current;
    }

    /// <summary>
    /// Returns the track that will play after the current one ends, without moving.
    /// Used to prefetch its stream in advance.
    /// </summary>
    public Track? PeekNext()
    {
        if (_order.Count == 0)
        {
            return null;
        }

        if (RepeatMode == RepeatMode.One)
        {
            return Current;
        }

        if (_position + 1 < _order.Count)
        {
            return _tracks[_order[_position + 1]];
        }

        return RepeatMode == RepeatMode.All ? _tracks[_order[0]] : null;
    }

    /// <summary>Moves to the previous track.</summary>
    /// <returns>The new current track (stays on the first track when repeat is off).</returns>
    public Track? MovePrevious()
    {
        if (_order.Count == 0)
        {
            return null;
        }

        if (_position > 0)
        {
            SetPosition(_position - 1);
        }
        else if (RepeatMode != RepeatMode.Off)
        {
            SetPosition(_order.Count - 1);
        }

        return Current;
    }

    /// <summary>Turns shuffle on or off. The current track keeps playing either way.</summary>
    public void SetShuffle(bool enabled)
    {
        if (IsShuffled == enabled)
        {
            return;
        }

        IsShuffled = enabled;

        if (_order.Count == 0)
        {
            return;
        }

        var currentTrackIndex = _order[_position];
        _order = CreateOrder(currentTrackIndex);
        _position = _order.IndexOf(currentTrackIndex);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Builds the play order. Natural order when shuffle is off; otherwise a random
    /// permutation that starts with <paramref name="firstTrackIndex"/>.
    /// </summary>
    private List<int> CreateOrder(int firstTrackIndex)
    {
        var order = Enumerable.Range(0, _tracks.Count).ToList();

        if (!IsShuffled)
        {
            return order;
        }

        order.Remove(firstTrackIndex);

        // Fisher-Yates shuffle: unbiased, O(n).
        for (var i = order.Count - 1; i > 0; i--)
        {
            var j = _random.Next(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }

        order.Insert(0, firstTrackIndex);
        return order;
    }

    private void SetPosition(int position)
    {
        var previous = Current;
        _position = position;

        if (!ReferenceEquals(previous, Current))
        {
            CurrentChanged?.Invoke(this, Current);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
