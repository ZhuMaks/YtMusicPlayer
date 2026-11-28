namespace YtMusicPlayer.Messages;

/// <summary>
/// Sent through <c>WeakReferenceMessenger</c> by the Ctrl+F shortcut (Windows): the search page
/// puts the cursor into its search box. The shortcut opens the page first.
/// </summary>
public sealed record FocusSearchMessage;
