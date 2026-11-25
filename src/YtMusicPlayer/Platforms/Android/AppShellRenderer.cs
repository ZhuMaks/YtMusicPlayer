using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Platform.Compatibility;

namespace YtMusicPlayer;

/// <summary>
/// Shell for Android with one change: tapping the tab that is already open goes back to its first
/// page, as in YouTube Music and Spotify (and as the sidebar does on the PC).
/// </summary>
/// <remarks>
/// MAUI calls ShellItemRenderer.OnTabReselected for that tap, but the method does nothing,
/// so a renderer that creates our own item renderer is registered for Shell in MauiProgram.
/// </remarks>
internal sealed class AppShellRenderer : ShellRenderer
{
    protected override IShellItemRenderer CreateShellItemRenderer(ShellItem shellItem) => new AppShellItemRenderer(this);
}

internal sealed class AppShellItemRenderer(IShellContext shellContext) : ShellItemRenderer(shellContext)
{
    protected override void OnTabReselected(ShellSection shellSection)
    {
        if (shellSection.Navigation.NavigationStack.Count > 1)
        {
            _ = shellSection.Navigation.PopToRootAsync();
        }
    }
}
