using System.Collections;

namespace YtMusicPlayer.Controls;

/// <summary>
/// Lets a long page of horizontal shelves (the home page) come back on screen quickly on Windows.
/// </summary>
/// <remarks>
/// Each shelf is a list (WinUI ListView). When Shell switches tabs, the page leaves the window,
/// and on its return every list builds all its visible cards again - on the home page about a
/// hundred cards in one go, which froze the window for about 0.7 s on every visit (and 1.6 s
/// when the saved feed first appeared at start).
///
/// So shelves that are not on screen are "parked": their items are taken away while the page is
/// away, and given back one shelf per frame once the page is back - top first, the visible ones
/// before everything else. A shelf keeps its fixed height meanwhile, so the page does not jump.
/// The collections themselves stay the view model's: only the list's link to them is paused.
/// </remarks>
internal sealed class ShelfParking
{
    // A shelf that ends this close below or above the visible part counts as visible.
    private const double Margin = 150;
    private static readonly TimeSpan s_stepDelay = TimeSpan.FromMilliseconds(30);

    private readonly ScrollView _scroll;
    private readonly Dictionary<CollectionView, IEnumerable> _parked = [];
    private int _generation;

    public ShelfParking(ScrollView scroll) => _scroll = scroll;

    /// <summary>
    /// Takes the items away from shelves that are not on screen. Before the first layout nothing
    /// is known about positions, so all but the first <paramref name="keepFirst"/> shelves are parked.
    /// </summary>
    public void Park(int keepFirst = 2)
    {
        _generation++;
        var laidOut = _scroll.Height > 0;
        var index = 0;
        foreach (var shelf in Shelves())
        {
            var keep = laidOut ? IsOnScreen(shelf) : index < keepFirst;
            index++;
            if (!keep && !_parked.ContainsKey(shelf) && shelf.ItemsSource is { } items)
            {
                _parked[shelf] = items;
                shelf.ItemsSource = null;
            }
        }
    }

    /// <summary>Gives the items back, the shelves on screen first, one shelf per frame.</summary>
    public void Restore()
    {
        var generation = ++_generation;
        var order = _parked.Keys.OrderByDescending(IsOnScreen).ThenBy(Top).ToList();

        void Next(int i)
        {
            // Parked again meanwhile (the user left the page): stop here.
            if (generation != _generation || i >= order.Count)
            {
                return;
            }

            var shelf = order[i];
            if (_parked.Remove(shelf, out var items))
            {
                shelf.ItemsSource = items;
            }

            _scroll.Dispatcher.DispatchDelayed(s_stepDelay, () => Next(i + 1));
        }

        Next(0);
    }

    private IEnumerable<CollectionView> Shelves() =>
        ((IVisualTreeElement)_scroll).GetVisualTreeDescendants().OfType<CollectionView>()
            .Where(c => c.ItemsLayout is LinearItemsLayout { Orientation: ItemsLayoutOrientation.Horizontal }
                or GridItemsLayout { Orientation: ItemsLayoutOrientation.Horizontal })
            .ToList();

    private bool IsOnScreen(CollectionView shelf)
    {
        // A hidden section (no items of that kind) has no size: nothing to show, so it can wait.
        if (shelf.Height <= 0)
        {
            return false;
        }

        var top = Top(shelf);
        return top + shelf.Height > _scroll.ScrollY - Margin
            && top < _scroll.ScrollY + _scroll.Height + Margin;
    }

    // Position within the scrolled content: the offsets of the shelf and its containers added up.
    private double Top(VisualElement shelf)
    {
        double y = 0;
        for (Element? element = shelf; element is VisualElement visual && element != _scroll; element = element.Parent)
        {
            y += visual.Y;
        }

        return y;
    }
}
