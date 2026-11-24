using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>Builds an endless-radio style list of tracks similar to a seed track.</summary>
public interface IRadioService
{
    /// <summary>Returns tracks similar to <paramref name="seed"/> (the seed itself excluded).</summary>
    /// <param name="seed">Track the radio starts from.</param>
    /// <param name="maxTracks">Upper limit of returned tracks.</param>
    /// <param name="cancellationToken">Token to cancel the request.</param>
    Task<IReadOnlyList<Track>> GetRadioAsync(Track seed, int maxTracks, CancellationToken cancellationToken = default);
}
