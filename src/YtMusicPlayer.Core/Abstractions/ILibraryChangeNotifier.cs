namespace YtMusicPlayer.Core.Abstractions;

/// <summary>Tells that the user changed the library (a like, a playlist edit), so it is worth syncing.</summary>
public interface ILibraryChangeNotifier
{
    /// <summary>Raised after a change was saved. May be raised on any thread.</summary>
    event EventHandler? Changed;
}
