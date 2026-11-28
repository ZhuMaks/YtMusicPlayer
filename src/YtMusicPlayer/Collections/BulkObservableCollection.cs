using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace YtMusicPlayer.Collections;

/// <summary>
/// An <see cref="ObservableCollection{T}"/> whose whole content can be swapped in one step.
/// </summary>
/// <remarks>
/// Clear + Add in a loop tells the list on screen about every item separately: for a playlist of
/// 300 tracks that is 300 updates, each with its own layout pass, and the page stutters while it
/// opens. <see cref="ReplaceAll"/> sends a single "reset" instead, and nothing at all when the new
/// items are the same as the old ones (reopening a tab with unchanged data costs nothing).
/// </remarks>
public sealed class BulkObservableCollection<T> : ObservableCollection<T>
{
    private static readonly PropertyChangedEventArgs s_countChanged = new(nameof(Count));
    private static readonly PropertyChangedEventArgs s_indexerChanged = new("Item[]");

    /// <summary>Replaces the content with <paramref name="items"/>.</summary>
    /// <returns>Whether anything changed.</returns>
    public bool ReplaceAll(IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var list = items as IReadOnlyList<T> ?? items.ToList();
        if (list.Count == Count && this.SequenceEqual(list))
        {
            return false;
        }

        CheckReentrancy();
        Items.Clear();
        foreach (var item in list)
        {
            Items.Add(item);
        }

        OnPropertyChanged(s_countChanged);
        OnPropertyChanged(s_indexerChanged);
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        return true;
    }
}
