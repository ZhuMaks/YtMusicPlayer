namespace YtMusicPlayer.Core.Models;

/// <summary>Public profile of the signed-in user.</summary>
/// <param name="Id">Stable account id (Google "sub").</param>
/// <param name="Name">Display name.</param>
/// <param name="Email">E-mail address, if the user shared it.</param>
/// <param name="PictureUrl">Avatar URL, if any.</param>
public sealed record UserProfile(string Id, string Name, string? Email = null, string? PictureUrl = null);
