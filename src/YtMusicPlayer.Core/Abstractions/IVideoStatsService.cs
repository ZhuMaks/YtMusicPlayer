namespace YtMusicPlayer.Core.Abstractions;

/// <summary>Public numbers of a video on YouTube.</summary>
public interface IVideoStatsService
{
    /// <summary>How many times the video was viewed on YouTube, or null when unknown.</summary>
    Task<long?> GetViewCountAsync(string trackId, CancellationToken cancellationToken = default);
}
