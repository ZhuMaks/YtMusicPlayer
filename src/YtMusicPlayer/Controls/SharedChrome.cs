namespace YtMusicPlayer.Controls;

/// <summary>
/// The one sidebar (Windows) and the one player bar of the app. The frame of the page on screen
/// (AppFrame) holds them; when another page appears, its frame takes them over.
/// </summary>
/// <remarks>
/// Every page used to have its own sidebar and player bar. So opening a playlist, an artist or Now
/// playing built both again (with a row for every playlist), every tab switch put another copy
/// on screen, and the hidden copies kept updating - the track position twice a second in each.
/// One instance that moves along is built once, and only it updates.
/// </remarks>
internal static class SharedChrome
{
    private static SideBarView? s_sidebar;
    private static PlayerBarView? s_playerBar;

    /// <summary>The sidebar; Windows only (Android navigates with the tab bar).</summary>
    public static SideBarView Sidebar => s_sidebar ??= Keep(new SideBarView());

    public static PlayerBarView PlayerBar => s_playerBar ??= Keep(new PlayerBarView());

    /// <summary>
    /// Forgets both (after a language change, when the whole Shell is built again): XAML texts are
    /// read when a view is created, so the new pages need new ones.
    /// </summary>
    public static void Reset()
    {
        Release(s_sidebar);
        Release(s_playerBar);
        s_sidebar = null;
        s_playerBar = null;
    }

    /// <summary>Moves <paramref name="view"/> into <paramref name="frame"/> (from the page it was on).</summary>
    public static void MoveTo(View view, Grid frame, int column, int row, int columnSpan = 1)
    {
        if (view.Parent == frame)
        {
            return;
        }

        if (view.Parent is Layout previous)
        {
            previous.Remove(view);
        }

        Grid.SetColumn(view, column);
        Grid.SetRow(view, row);
        Grid.SetColumnSpan(view, columnSpan);
        frame.Add(view);
    }

    // A page Shell throws away (a closed playlist) may still hold the view for a moment; its native
    // views must survive that, so MAUI must not tear them down together with the page.
    private static T Keep<T>(T view)
        where T : View
    {
        HandlerProperties.SetDisconnectPolicy(view, HandlerDisconnectPolicy.Manual);
        return view;
    }

    private static void Release(View? view)
    {
        if (view?.Parent is Layout parent)
        {
            parent.Remove(view);
        }

        view?.DisconnectHandlers();
    }
}
