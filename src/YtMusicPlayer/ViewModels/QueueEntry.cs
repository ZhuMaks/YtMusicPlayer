using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.ViewModels;

/// <summary>Where a track of the queue stands relative to the one playing.</summary>
public enum QueueEntryKind
{
    /// <summary>Earlier in the queue: played already, or skipped when the list was started further down.</summary>
    Before,

    /// <summary>Playing now.</summary>
    Current,

    /// <summary>Plays later.</summary>
    Next,
}

/// <summary>
/// One row of the queue list on Now playing. The list shows the whole queue - what came before,
/// what plays now, what comes next - so where the queue started and what just played stay
/// visible after the track changes, and a tap on an earlier track goes back to it.
/// </summary>
/// <param name="Track">The track.</param>
/// <param name="Kind">Before, current or next.</param>
/// <param name="Index">Its index in the queue's history (Before) or upcoming list (Next).</param>
public sealed record QueueEntry(Track Track, QueueEntryKind Kind, int Index)
{
    public bool IsCurrent => Kind == QueueEntryKind.Current;

    // Bound directly (not set by a trigger): lists reuse rows, and a trigger left the tint behind
    // on rows that showed the playing track before.
    private static readonly SolidColorBrush s_currentBackground = new(Color.FromArgb("#2A2A2A"));

    /// <summary>The playing row is tinted; the others have no background of their own.</summary>
    public Brush? RowBackground => IsCurrent ? s_currentBackground : null;

    /// <summary>Earlier tracks are dimmed; the playing one is fully bright.</summary>
    public double Opacity => Kind == QueueEntryKind.Before ? 0.55 : 1;
}
