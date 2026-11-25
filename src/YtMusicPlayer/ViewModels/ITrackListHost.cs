using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.ViewModels;

/// <summary>
/// Implemented by ViewModels of pages that show a list of tracks the user can take a track out of.
/// The "..." menu asks the current page for this, so every list decides what "remove" means:
/// hide it from a mix for now, delete it from an own playlist, take it out of the queue, unlike it.
/// </summary>
public interface ITrackListHost
{
    /// <summary>Text of the remove action in the "..." menu, or null if this list has none.</summary>
    string? RemoveActionText { get; }

    /// <summary>Takes <paramref name="track"/> out of this list.</summary>
    Task RemoveAsync(Track track);
}
