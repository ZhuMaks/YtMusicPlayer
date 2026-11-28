using Microsoft.Maui.Controls.Handlers.Items;

namespace YtMusicPlayer;

/// <summary>
/// Makes the horizontal shelves (home page, library) cheaper while the page scrolls up and down.
/// </summary>
/// <remarks>
/// Each shelf is a RecyclerView inside the page's vertical scroll view:
/// - HasFixedSize: when a shelf's height is fixed in XAML, so Android need not measure the whole shelf
///   again whenever its items change or are recycled;
/// - nested scrolling off: a vertical swipe that starts on a shelf goes straight to the page
///   instead of being offered to the shelf first;
/// - a few more cards kept ready: swiping a shelf back and forth reuses them without rebinding.
/// </remarks>
internal static class ShelfTuning
{
    public static void Register() =>
        CollectionViewHandler.Mapper.AppendToMapping(nameof(ShelfTuning), (handler, view) =>
        {
            if (handler.PlatformView is AndroidX.RecyclerView.Widget.RecyclerView recycler
                && view is StructuredItemsView
                {
                    ItemsLayout: LinearItemsLayout { Orientation: ItemsLayoutOrientation.Horizontal }
                        or GridItemsLayout { Orientation: ItemsLayoutOrientation.Horizontal },
                })
            {
                // Only when the height really is fixed - otherwise a shelf that starts empty would keep
                // its empty height after the items arrive.
                recycler.HasFixedSize = view.HeightRequest > 0;
                recycler.NestedScrollingEnabled = false;
                recycler.SetItemViewCacheSize(8);
            }
        });
}
