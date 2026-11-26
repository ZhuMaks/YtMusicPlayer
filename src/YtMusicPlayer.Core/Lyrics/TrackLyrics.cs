namespace YtMusicPlayer.Core.Lyrics;

/// <summary>One line of lyrics; <paramref name="Time"/> is when it is sung (zero for unsynced lyrics).</summary>
public sealed record LyricLine(TimeSpan Time, string Text);

/// <summary>The lyrics of a track.</summary>
/// <param name="Lines">In order.</param>
/// <param name="IsSynced">True when every line has its time, so the current line can follow the music.</param>
public sealed record TrackLyrics(IReadOnlyList<LyricLine> Lines, bool IsSynced)
{
    /// <summary>Index of the line being sung at <paramref name="position"/>, or -1 before the first one.</summary>
    /// <remarks>Binary search: called twice a second while a track plays.</remarks>
    public int LineAt(TimeSpan position)
    {
        if (!IsSynced || Lines.Count == 0)
        {
            return -1;
        }

        int low = 0, high = Lines.Count - 1, found = -1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            if (Lines[middle].Time <= position)
            {
                found = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return found;
    }
}
