using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube.Playback;

/// <summary>
/// Non-music parts of music videos from SponsorBlock (sponsor.ajay.app), the open database
/// where people mark such parts; the "music_offtopic" category is exactly that.
/// </summary>
/// <remarks>
/// Asked by the first characters of the video id's SHA-256 hash, as SponsorBlock recommends: the
/// server returns the segments of every video with that prefix, so it never learns which one is
/// being played.
/// </remarks>
public sealed class SponsorBlockService(HttpClient http) : ISkipSegmentService
{
    private const string Query = "?categories=%5B%22music_offtopic%22%5D&actionTypes=%5B%22skip%22%5D";

    private readonly ConcurrentDictionary<string, IReadOnlyList<SkipSegment>> _cache = new(StringComparer.Ordinal);

    public async Task<IReadOnlyList<SkipSegment>> GetSegmentsAsync(string trackId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trackId);

        if (_cache.TryGetValue(trackId, out var known))
        {
            return known;
        }

        var prefix = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(trackId)))[..4];
        using var response = await http.GetAsync($"https://sponsor.ajay.app/api/skipSegments/{prefix}{Query}", cancellationToken).ConfigureAwait(false);

        // 404: nothing marked for any video with this prefix.
        var segments = response.StatusCode == HttpStatusCode.NotFound
            ? []
            : Parse(await response.EnsureSuccessStatusCode().Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false), trackId);

        _cache[trackId] = segments;
        return segments;
    }

    /// <summary>The segments of one video from a hash-prefix answer.</summary>
    public static IReadOnlyList<SkipSegment> Parse(string json, string trackId)
    {
        try
        {
            var videos = JsonSerializer.Deserialize(json, SponsorBlockJsonContext.Default.SponsorBlockVideoArray) ?? [];
            return videos
                .Where(v => v.VideoId == trackId)
                .SelectMany(v => v.Segments ?? [])
                .Where(s => s.Segment is [var start, var end] && end > start)
                .Select(s => new SkipSegment(TimeSpan.FromSeconds(s.Segment![0]), TimeSpan.FromSeconds(s.Segment[1])))
                .OrderBy(s => s.Start)
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }
}

internal sealed record SponsorBlockVideo(
    [property: JsonPropertyName("videoID")] string? VideoId,
    [property: JsonPropertyName("segments")] SponsorBlockSegment[]? Segments);

internal sealed record SponsorBlockSegment([property: JsonPropertyName("segment")] double[]? Segment);

[JsonSerializable(typeof(SponsorBlockVideo[]))]
internal sealed partial class SponsorBlockJsonContext : JsonSerializerContext
{
}
