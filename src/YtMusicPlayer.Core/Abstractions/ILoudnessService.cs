namespace YtMusicPlayer.Core.Abstractions;

/// <summary>How loud a track is compared with YouTube's reference level.</summary>
public interface ILoudnessService
{
    /// <summary>
    /// Loudness in dB relative to the reference: positive is louder (YouTube turns such videos down
    /// by that much), negative is quieter. Null when unknown (offline, not published).
    /// </summary>
    Task<double?> GetLoudnessDbAsync(string trackId, CancellationToken cancellationToken = default);
}
