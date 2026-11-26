using System.Collections.Concurrent;
using YoutubeExplode;
using YtMusicPlayer.Core.Abstractions;

namespace YtMusicPlayer.YouTube;

/// <summary>View counts through YoutubeExplode, remembered for the session (they change slowly).</summary>
public sealed class YoutubeExplodeVideoStatsService(YoutubeClient client) : IVideoStatsService
{
    private readonly ConcurrentDictionary<string, long?> _views = new(StringComparer.Ordinal);

    public async Task<long?> GetViewCountAsync(string trackId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);

        if (_views.TryGetValue(trackId, out var known))
        {
            return known;
        }

        var video = await client.Videos.GetAsync(trackId, cancellationToken).ConfigureAwait(false);
        long? views = video.Engagement.ViewCount > 0 ? video.Engagement.ViewCount : null;
        _views[trackId] = views;
        return views;
    }
}
