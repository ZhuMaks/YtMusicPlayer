using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Playback;
using YtMusicPlayer.Services;
using YtMusicPlayer.ViewModels;

namespace YtMusicPlayer;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    // App is created by the DI container (UseMauiApp<App>), so it can receive dependencies.
    public App(IServiceProvider services, PlayerViewModel player, TrackMenu trackMenu, SidebarViewModel sidebar)
    {
        _services = services;
        InitializeComponent();
        UserAppTheme = AppTheme.Dark;

        // App-wide objects used by shared templates and the app layout:
        // "Player" tells every track row which track is playing and feeds the player bar,
        // "TrackMenu" is the "..." menu, "Sidebar" feeds the desktop sidebar.
        Resources["Player"] = player;
        Resources["TrackMenu"] = trackMenu;
        Resources["Sidebar"] = sidebar;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new AppShell()) { Title = "YtMusicPlayer" };

        // MAUI does not dispose singletons when the window closes. Without this the audio player
        // and the progress timer keep running, and the process lingers or exits with an error.
        window.Destroying += (_, _) => ShutDown();
        return window;
    }

    private void ShutDown()
    {
        _services.GetRequiredService<PlayerViewModel>().Dispose();
        _services.GetRequiredService<PlayerService>().Dispose();
        if (_services.GetRequiredService<IAudioPlayer>() is IDisposable audioPlayer)
        {
            audioPlayer.Dispose();
        }
    }
}
