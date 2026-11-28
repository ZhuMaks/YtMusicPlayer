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

    // Tracks the user removed from the queue: they stay in _tracks (so indexes do not shift and
    // autoplay does not add them again) but are never put back into the play order.
    private readonly HashSet<int> _removed = [];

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

    /// <summary>Tracks already played before the current one, in play order (oldest first).</summary>
    public IReadOnlyList<Track> History => _position <= 0
        ? []
        : _order.Take(_position).Select(i => _tracks[i]).ToList();

    /// <summary>
    /// Goes back to a track that already played (index into <see cref="History"/>, 0 = the first
    /// one). The tracks after it stay where they are, so the queue can be played on from there.
    /// </summary>
    public Track? JumpToHistory(int historyIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(historyIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(historyIndex, Math.Max(_position, 0));

        SetPosition(historyIndex);
        return Current;
    }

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

    /// <summary>Removes every upcoming occurrence of a track ("not now"); the current track keeps playing.</summary>
    /// <returns>True if something was removed.</returns>
    public bool RemoveUpcoming(string trackId)
    {
        var removedAny = false;
        for (var i = _order.Count - 1; i > _position; i--)
        {
            if (_tracks[_order[i]].Id == trackId)
            {
                _removed.Add(_order[i]);
                _order.RemoveAt(i);
                removedAny = true;
            }
        }

        if (removedAny)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return removedAny;
    }

    /// <summary>
    /// Puts the upcoming tracks into the order the user arranged (drag and drop in "Up next").
    /// </summary>
    /// <param name="trackIds">
    /// Ids of upcoming tracks in the new order. It may cover only the start of the list (the UI
    /// shows the first 100): tracks it does not mention keep their order after the listed ones.
    /// Unknown ids are ignored.
    /// </param>
    /// <remarks>Only the play order changes: turning shuffle off or on builds a fresh order again.</remarks>
    public void ReorderUpcoming(IReadOnlyList<string> trackIds)
    {
        ArgumentNullException.ThrowIfNull(trackIds);

        // Upcoming entries of _order, still unassigned. A track can appear more than once
        // (Load does not deduplicate), so each id takes the first unassigned entry with it.
        var remaining = _order.Skip(_position + 1).ToList();
        var reordered = new List<int>(remaining.Count);
        foreach (var id in trackIds)
        {
            var i = remaining.FindIndex(index => _tracks[index].Id == id);
            if (i >= 0)
            {
                reordered.Add(remaining[i]);
                remaining.RemoveAt(i);
            }
        }

        reordered.AddRange(remaining);
        _order.RemoveRange(_position + 1, reordered.Count);
        _order.InsertRange(_position + 1, reordered);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Puts a track right after the current one (moves it if it is already upcoming).</summary>
    public void PlayNext(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);

        if (_position < 0)
        {
            Enqueue(track);
            return;
        }

        RemoveUpcomingSilently(track.Id);

        var index = _tracks.FindIndex(t => t.Id == track.Id);
        if (index < 0)
        {
            _tracks.Add(track);
            index = _tracks.Count - 1;
        }

        _removed.Remove(index);
        _order.Insert(_position + 1, index);
        Changed?.Invoke(this, EventArgs.Empty);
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

        // Remember the current track BEFORE the list is replaced: comparing afterwards would look
        // at the new list twice and miss the change (e.g. one-track radio lists, always position 0).
        var previous = Current;

        _tracks.Clear();
        _tracks.AddRange(tracks);
        _removed.Clear();

        if (_tracks.Count == 0)
        {
            _order = [];
            SetPosition(-1, previous);
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(startIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(startIndex, _tracks.Count);

        _order = CreateOrder(startIndex);
        SetPosition(_order.IndexOf(startIndex), previous);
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
        var order = Enumerable.Range(0, _tracks.Count).Where(i => i == firstTrackIndex || !_removed.Contains(i)).ToList();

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

    private void RemoveUpcomingSilently(string trackId)
    {
        for (var i = _order.Count - 1; i > _position; i--)
        {
            if (_tracks[_order[i]].Id == trackId)
            {
                _order.RemoveAt(i);
            }
        }
    }

    /// <param name="position">New position inside the play order.</param>
    /// <param name="previousTrack">The track that was current before the change, when the caller had to
    /// capture it earlier (Load replaces the list first); by default it is read here.</param>
    private void SetPosition(int position, Track? previousTrack = null)
    {
        var previous = previousTrack ?? Current;
        _position = position;

        if (!ReferenceEquals(previous, Current))
        {
            CurrentChanged?.Invoke(this, Current);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
