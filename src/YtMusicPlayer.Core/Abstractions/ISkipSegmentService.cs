using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>Parts of a music video that are not music (talking, intros, credits), marked by people.</summary>
public interface ISkipSegmentService
{
    Task<IReadOnlyList<SkipSegment>> GetSegmentsAsync(string trackId, CancellationToken cancellationToken = default);
}
