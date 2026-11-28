namespace YtMusicPlayer.Core.Abstractions;

/// <summary>
/// View counts of many videos in one request (the YouTube Data API answers 50 at a time) -
/// so a whole list gets its counts at once instead of row by row.
/// </summary>
public interface IViewCountBatch
{
    /// <summary>At most this many ids per <see cref="GetAsync"/> call.</summary>
    int MaxIds { get; }

    /// <summary>False when it can't be used now (not signed in); then counts are asked per video.</summary>
    bool IsAvailable { get; }

    /// <summary>Video id to view count, for the ids YouTube knows (deleted or private ones are left out).</summary>
    Task<IReadOnlyDictionary<string, long>> GetAsync(IReadOnlyCollection<string> videoIds, CancellationToken cancellationToken = default);
}
