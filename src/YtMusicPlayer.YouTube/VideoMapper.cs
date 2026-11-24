using System.Globalization;
using YoutubeExplode.Videos;
using YtMusicPlayer.Core.Metadata;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube;

/// <summary>Converts YoutubeExplode videos (search results, playlist/mix items) to <see cref="Track"/>s.</summary>
internal static class VideoMapper
{
    // Longer videos are usually mixes, podcasts or full albums, not single tracks.
    private static readonly TimeSpan s_maxTrackLength = TimeSpan.FromMinutes(20);

    /// <summary>Returns the track, or null for live streams and over-long videos.</summary>
    public static Track? ToTrack(IVideo video)
    {
        if (video.Duration is not { } duration || duration == TimeSpan.Zero || duration > s_maxTrackLength)
        {
            return null;
        }

        var (artist, title) = TrackTitleParser.Parse(video.Title, video.Author.ChannelTitle);
        return new Track(video.Id.Value, title, artist, duration, ThumbnailUrl(video.Id.Value));
    }

    /// <summary>
    /// hqdefault (480x360) exists for every video. The larger maxresdefault/sddefault are generated
    /// only for some videos, and a missing one shows up as a broken cover.
    /// </summary>
    public static string ThumbnailUrl(string videoId) =>
        string.Create(CultureInfo.InvariantCulture, $"https://i.ytimg.com/vi/{videoId}/hqdefault.jpg");
}
