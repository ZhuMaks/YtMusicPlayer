using System.ComponentModel;
using System.Windows.Input;

namespace YtMusicPlayer.Services;

/// <summary>Playing on another device (Google Cast: a Chromecast, an Android TV).</summary>
/// <remarks>Android only; elsewhere <see cref="NoCastController"/>, whose button stays hidden.</remarks>
public interface ICastController : INotifyPropertyChanged
{
    /// <summary>True when casting is possible here (Android with Google Play services).</summary>
    bool IsAvailable { get; }

    /// <summary>True while a cast device plays.</summary>
    bool IsCasting { get; }

    /// <summary>The cast button's icon (connected or not).</summary>
    string Icon { get; }

    /// <summary>Opens the list of devices, or the connected device's controls.</summary>
    ICommand ShowDevicesCommand { get; }
}

/// <summary>No casting (Windows, or Android without Google Play services).</summary>
public sealed class NoCastController : ICastController
{
    public event PropertyChangedEventHandler? PropertyChanged
    {
        add { }
        remove { }
    }

    public bool IsAvailable => false;

    public bool IsCasting => false;

    public string Icon => "icon_cast.png";

    public ICommand ShowDevicesCommand { get; } = new Command(() => { });
}
