namespace YtMusicPlayer.Messages;

/// <summary>
/// Sent through <c>WeakReferenceMessenger</c> when the library changed in bulk (history import),
/// so pages that show recommendations rebuild them. The sender does not need to know who listens,
/// and listeners are held weakly, so a closed page is never kept alive by the messenger.
/// </summary>
public sealed record LibraryUpdatedMessage;
