namespace YtMusicPlayer.Core.Models;

/// <summary>A YouTube channel: who uploaded a track (often not the artist named in the title).</summary>
/// <param name="Id">YouTube channel id.</param>
/// <param name="Title">Channel name.</param>
/// <param name="AvatarUrl">Channel picture, if known.</param>
public sealed record ChannelInfo(string Id, string Title, string? AvatarUrl);
