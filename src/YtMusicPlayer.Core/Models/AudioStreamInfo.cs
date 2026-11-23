namespace YtMusicPlayer.Core.Models;

/// <summary>
/// A resolved, directly playable audio stream for a track.
/// YouTube stream URLs are temporary, so this must be resolved right before playback
/// and never stored in the database.
/// </summary>
/// <param name="Url">Direct stream URL.</param>
/// <param name="Container">Container format, e.g. "webm" or "mp4".</param>
/// <param name="Codec">Audio codec, e.g. "opus" or "mp4a".</param>
/// <param name="BitrateKbps">Approximate bitrate in kbit/s.</param>
/// <param name="ExpiresAt">When the URL stops working, if known.</param>
public sealed record AudioStream(
    Uri Url,
    string Container,
    string Codec,
    int BitrateKbps,
    DateTimeOffset? ExpiresAt = null);
