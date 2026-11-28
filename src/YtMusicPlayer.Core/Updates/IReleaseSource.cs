namespace YtMusicPlayer.Core.Updates;

/// <summary>Where published versions of the app are found (the GitHub releases of the repository).</summary>
public interface IReleaseSource
{
    /// <summary>The newest published release, or null when there is none.</summary>
    Task<AppRelease?> GetLatestAsync(CancellationToken cancellationToken = default);
}
