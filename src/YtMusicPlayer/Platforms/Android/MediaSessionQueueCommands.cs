using System.Reflection;
using AndroidX.Media3.Session;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;

namespace YtMusicPlayer;

/// <summary>
/// Puts <see cref="QueueCommandsPlayer"/> into the media session the toolkit created, and turns on
/// audio focus handling for its player (<see cref="AudioFocus"/>).
/// </summary>
/// <remarks>
/// MediaElement keeps its session private, so it is read by reflection. typeof(...) with literal
/// member names lets the trimmer see what is used. If a toolkit update renames the members, this
/// simply finds nothing: playback works as before, only without the next button.
/// </remarks>
internal static class MediaSessionQueueCommands
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>True once the session plays through the wrapper (also when it already did).</summary>
    public static bool TryInstall(MediaElement view, Action next, Action previous)
    {
        if (view.Handler is not MediaElementHandler handler)
        {
            return false; // the view is not on screen yet: no session
        }

        var manager = typeof(MediaElementHandler).GetProperty("MediaManager", Members)?.GetValue(handler) as MediaManager;
        var session = manager is null ? null : typeof(MediaManager).GetField("session", Members)?.GetValue(manager) as MediaSession;
        if (session?.Player is not { } player)
        {
            return false;
        }

        if (player is not QueueCommandsPlayer)
        {
            // First time for this player (a new window brings a new one).
            AudioFocus.Enable(player);
            session.Player = new QueueCommandsPlayer(player, next, previous);
        }

        return true;
    }
}
