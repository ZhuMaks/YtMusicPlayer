using YtMusicPlayer.Core.Downloads;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Data.Entities;

/// <summary>A track kept on this device. Self-contained (not tied to Tracks), and never synced.</summary>
public sealed class DownloadEntity
{
    public required string TrackId { get; set; }

    public required string Title { get; set; }

    public required string Artist { get; set; }

    public TimeSpan Duration { get; set; }

    /// <summary>The saved cover file, or the web address if the cover could not be saved.</summary>
    public string? ThumbnailUrl { get; set; }

    public required string FilePath { get; set; }

    public long SizeBytes { get; set; }

    public DateTime DownloadedAtUtc { get; set; }

    /// <summary>Kept by the smart cache rather than by the user.</summary>
    public bool IsAutomatic { get; set; }

    public static DownloadEntity FromModel(DownloadedTrack download) => new()
    {
        TrackId = download.Track.Id,
        Title = download.Track.Title,
        Artist = download.Track.Artist,
        Duration = download.Track.Duration,
        ThumbnailUrl = download.Track.ThumbnailUrl,
        FilePath = download.FilePath,
        SizeBytes = download.SizeBytes,
        DownloadedAtUtc = download.DownloadedAt.UtcDateTime,
        IsAutomatic = download.IsAutomatic,
    };

    public DownloadedTrack ToModel() => new(
        new Track(TrackId, Title, Artist, Duration, ThumbnailUrl),
        FilePath,
        SizeBytes,
        new DateTimeOffset(DateTime.SpecifyKind(DownloadedAtUtc, DateTimeKind.Utc)),
        IsAutomatic);
}
