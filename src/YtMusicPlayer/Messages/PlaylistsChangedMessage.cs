namespace YtMusicPlayer.Messages;

/// <summary>
/// Sent through <c>WeakReferenceMessenger</c> after own playlists were created, changed or deleted.
/// The sidebar and the library refresh their lists; the sender doesn't need to know who listens,
/// and listeners are held weakly, so a closed page is never kept alive by the messenger.
/// </summary>
public sealed record PlaylistsChangedMessage;
