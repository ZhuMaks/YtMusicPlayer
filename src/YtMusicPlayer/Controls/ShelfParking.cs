using System.Collections;
using YtMusicPlayer.Services;

namespace YtMusicPlayer.Controls;

/// <summary>
/// Lets a long page of horizontal shelves (the home page) come back on screen quickly.
/// </summary>
/// <remarks>
/// Coming back to the home page cost far more than to any other tab: both platforms lay out every
/// shelf again (13 shelves, about a hundred cards), and Windows even builds all their cards anew.
/// That froze the window for about 0.7 s on every visit (1.6 s when the saved feed first appeared
/// at start) and was the slowest tab switch on a phone too.
///
/// So shelves that are not on screen are "parked" while the page is away and come back one by one
/// once it is back - the visible ones first, the rest only while the user is not scrolling:
/// - Windows: the list's link to its items is paused (a WinUI list builds its cards again anyway);
/// - Android: the shelf is hidden, its cards stay built, and a hidden view is not laid out.
/// A shelf's section keeps its height meanwhile, so the page does not jump.
/// </remarks>
internal sealed class ShelfParking
{
    // A shelf that ends this close below or above the visible part counts as visible.
    private const double Margin = 150;
    private static readonly TimeSpan s_stepDelay = TimeSpan.FromMilliseconds(30);
    private static readonly TimeSpan s_quiet = TimeSpan.FromMilliseconds(300);

    private readonly ScrollView _scroll;
    private readonly Dictionary<CollectionView, Parked> _parked = [];
    private int _generation;

    public ShelfParking(ScrollView scroll) => _scroll = scroll;

    /// <summary>
    /// Parks the shelves that are not on screen. Before the first layout nothing is known about
    /// positions, so all but the first <paramref name="keepFirst"/> shelves are parked.
    /// </summary>
    public void Park(int keepFirst = 2)
    {
        _generation++;
        var laidOut = _scroll.Height > 0;
        var index = 0;
        foreach (var shelf in Shelves())
        {
            var section = SectionOf(shelf);
            var keep = laidOut ? IsOnScreen(section) : index < keepFirst;
            index++;
            if (!keep && !_parked.ContainsKey(shelf))
            {
                _parked[shelf] = ParkOne(shelf, section);
            }
        }
    }

    /// <summary>Brings the parked shelves back: the ones on screen first, then one per quiet moment.</summary>
    public async void Restore()
    {
        var generation = ++_generation;
        var order = _parked.Keys
            .OrderByDescending(s => IsOnScreen(SectionOf(s)))
            .ThenBy(s => Top(SectionOf(s)))
            .ToList();

        foreach (var shelf in order)
        {
            // Not while the user scrolls: each shelf is laid out (and on Windows built) when it comes back.
            await ScrollActivity.WaitForQuietAsync(s_quiet);

            // Parked again meanwhile (the user left the page): stop here.
            if (generation != _generation)
            {
                return;
            }

            if (_parked.Remove(shelf, out var parked))
            {
                Unpark(shelf, parked);
            }

            await Task.Delay(s_stepDelay);
        }
    }

    private static Parked ParkOne(CollectionView shelf, VisualElement section)
    {
#if WINDOWS
        var items = shelf.ItemsSource;
        shelf.ItemsSource = null;
        return new Parked(items, section, PinnedHeight: false);
#else
        // The section keeps its height (its title and the hidden shelf), so nothing below moves.
        var pinned = section != shelf && section.Height > 0;
        if (pinned)
        {
            section.HeightRequest = section.Height;
        }

        shelf.IsVisible = false;
        return new Parked(null, section, pinned);
#endif
    }

    private static void Unpark(CollectionView shelf, Parked parked)
    {
#if WINDOWS
        shelf.ItemsSource = parked.Items;
#else
        shelf.IsVisible = true;
        if (parked.PinnedHeight)
        {
            parked.Section.HeightRequest = -1;
        }
#endif
    }

    private IEnumerable<CollectionView> Shelves() =>
        ((IVisualTreeElement)_scroll).GetVisualTreeDescendants().OfType<CollectionView>()
            .Where(c => c.ItemsLayout is LinearItemsLayout { Orientation: ItemsLayoutOrientation.Horizontal }
                or GridItemsLayout { Orientation: ItemsLayoutOrientation.Horizontal })
            .ToList();

    // The shelf with its title: the part of the page that has to keep its place.
    private static VisualElement SectionOf(CollectionView shelf) => shelf.Parent as VisualElement ?? shelf;

    private bool IsOnScreen(VisualElement section)
    {
        // A hidden section (no items of that kind) has no size: nothing to show, so it can wait.
        if (section.Height <= 0)
        {
            return false;
        }

        var top = Top(section);
        return top + section.Height > _scroll.ScrollY - Margin
            && top < _scroll.ScrollY + _scroll.Height + Margin;
    }

    // Position within the scrolled content: the offsets of the element and its containers added up.
    private double Top(VisualElement element)
    {
        double y = 0;
        for (Element? current = element; current is VisualElement visual && current != _scroll; current = current.Parent)
        {
            y += visual.Y;
        }

        return y;
    }

    private readonly record struct Parked(IEnumerable? Items, VisualElement Section, bool PinnedHeight);
}
