namespace YtMusicPlayer.Messages;

/// <summary>
/// Sent after the UI language changed, just before the Shell is rebuilt. Pages get their texts
/// again anyway; app-wide view models use it to redo texts they built in C# (greeting, statuses).
/// </summary>
public sealed record LanguageChangedMessage;
