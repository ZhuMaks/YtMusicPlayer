namespace YtMusicPlayer.Services;

/// <summary>
/// Knows whether the user is scrolling right now (any list or page), so that work which changes
/// what is on screen can wait for a quiet moment instead of making the scrolling stutter.
/// </summary>
/// <remarks>
/// Fed by the Scrolled events of all lists and scroll views (registered once, in
/// <see cref="Register"/>). Only a timestamp: reading and writing it costs nothing.
/// </remarks>
public static class ScrollActivity
{
    private static long s_lastScrollTicks = long.MinValue / 2;

    /// <summary>True while the user scrolled within the last <paramref name="quietFor"/>.</summary>
    public static bool IsScrolling(TimeSpan quietFor) =>
        Environment.TickCount64 - Interlocked.Read(ref s_lastScrollTicks) < quietFor.TotalMilliseconds;

    /// <summary>Waits (asynchronously) until nobody scrolled for <paramref name="quietFor"/>.</summary>
    public static async Task WaitForQuietAsync(TimeSpan quietFor)
    {
        while (IsScrolling(quietFor))
        {
            await Task.Delay(150).ConfigureAwait(true);
        }
    }

    /// <summary>Listens to every list and scroll view of the app. Call once at start.</summary>
    public static void Register()
    {
        Microsoft.Maui.Controls.Handlers.Items.CollectionViewHandler.Mapper.AppendToMapping(nameof(ScrollActivity), (_, view) =>
        {
            if (view is ItemsView items)
            {
                items.Scrolled -= OnItemsScrolled;
                items.Scrolled += OnItemsScrolled;
            }
        });

        Microsoft.Maui.Handlers.ScrollViewHandler.Mapper.AppendToMapping(nameof(ScrollActivity), (_, view) =>
        {
            if (view is ScrollView scroll)
            {
                scroll.Scrolled -= OnScrollViewScrolled;
                scroll.Scrolled += OnScrollViewScrolled;
            }
        });
    }

    private static void OnItemsScrolled(object? sender, ItemsViewScrolledEventArgs e) => Touch();

    private static void OnScrollViewScrolled(object? sender, ScrolledEventArgs e) => Touch();

    private static void Touch() => Interlocked.Exchange(ref s_lastScrollTicks, Environment.TickCount64);
}
