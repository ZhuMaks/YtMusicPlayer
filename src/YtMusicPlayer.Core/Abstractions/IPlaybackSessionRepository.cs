using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>Playback sessions of all the user's devices (this one is saved here, others arrive through sync).</summary>
public interface IPlaybackSessionRepository
{
    /// <summary>Saves the session of a device (replaces its previous one).</summary>
    Task SaveAsync(PlaybackSession session, CancellationToken cancellationToken = default);

    /// <summary>Sessions of all devices.</summary>
    Task<IReadOnlyList<PlaybackSession>> GetAllAsync(CancellationToken cancellationToken = default);
}
