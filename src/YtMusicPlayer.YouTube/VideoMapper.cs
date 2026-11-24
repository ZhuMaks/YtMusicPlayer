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
    /// mqdefault (320x180) exists for every video and is a clean 16:9 frame. hqdefault is 4:3 with
    /// black bars above and below, and maxresdefault/sddefault exist only for some videos.
    /// </summary>
    public static string ThumbnailUrl(string videoId) =>
        string.Create(CultureInfo.InvariantCulture, $"https://i.ytimg.com/vi/{videoId}/mqdefault.jpg");
}
