namespace YtMusicPlayer.Messages;

/// <summary>
/// Sent on the UI thread after sync brought changes from another device into the local library
/// (likes, playlists, search history, settings, history). Pages that show such data reload it.
/// </summary>
public sealed record LibrarySyncedMessage;
