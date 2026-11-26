using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Playback;

/// <summary>
/// Jumps over the non-music parts of music videos (talking, skits, long intros and credits),
/// using the segments people marked in SponsorBlock's "music_offtopic" category.
/// </summary>
/// <remarks>
/// The app asks <see cref="GetSkipTarget"/> as the position moves. Each segment is skipped once:
/// if the user seeks back into it, they apparently want to hear it.
/// </remarks>
public sealed class OffTopicSkipper
{
    private readonly ISkipSegmentService _segments;
    private readonly Lock _lock = new();
    private string? _trackId;
    private IReadOnlyList<SkipSegment> _current = [];
    private readonly HashSet<SkipSegment> _skipped = [];

    public OffTopicSkipper(ISkipSegmentService segments)
    {
        _segments = segments;
    }

    public bool IsEnabled { get; set; } = true;

    /// <summary>Loads the segments of a track that has started (failures just mean nothing is skipped).</summary>
    public async Task LoadAsync(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);

        lock (_lock)
        {
            _trackId = track.Id;
            _current = [];
            _skipped.Clear();
        }

        if (!IsEnabled)
        {
            return;
        }

        IReadOnlyList<SkipSegment> segments;
        try
        {
            segments = await _segments.GetSegmentsAsync(track.Id).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return;
        }

        lock (_lock)
        {
            if (_trackId == track.Id)
            {
                _current = segments;
            }
        }
    }

    /// <summary>Where to jump to when <paramref name="position"/> is inside a segment not skipped yet, else null.</summary>
    public TimeSpan? GetSkipTarget(string trackId, TimeSpan position)
    {
        if (!IsEnabled)
        {
            return null;
        }

        lock (_lock)
        {
            if (_trackId != trackId)
            {
                return null;
            }

            // Not in the last half second of a segment: the jump would be pointless.
            var segment = _current.FirstOrDefault(s =>
                position >= s.Start && position < s.End - TimeSpan.FromSeconds(0.5) && !_skipped.Contains(s));
            if (segment is null)
            {
                return null;
            }

            _skipped.Add(segment);
            return segment.End;
        }
    }
}
