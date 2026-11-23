namespace YtMusicPlayer.Core.Models;

/// <summary>
/// Information about a resolved, directly playable audio stream for a track
/// (where to get it and in what format) - not the audio data itself.
/// YouTube stream URLs are temporary, so this must be resolved right before playback
/// and never stored in the database.
/// </summary>
/// <param name="Url">Direct stream URL.</param>
/// <param name="Container">Container format, e.g. "webm" or "mp4".</param>
/// <param name="Codec">Audio codec, e.g. "opus" or "mp4a".</param>
/// <param name="BitrateKbps">Approximate bitrate in kbit/s.</param>
/// <param name="ExpiresAt">When the URL stops working, if known.</param>
public sealed record AudioStreamInfo(
    Uri Url,
    string Container,
    string Codec,
    int BitrateKbps,
    DateTimeOffset? ExpiresAt = null);
