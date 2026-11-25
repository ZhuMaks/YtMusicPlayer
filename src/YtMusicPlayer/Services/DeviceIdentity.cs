using YtMusicPlayer.Core.Abstractions;

namespace YtMusicPlayer.Services;

/// <summary>This installation: a random id kept in preferences and the device's own name.</summary>
public sealed class DeviceIdentity : IDeviceIdentity
{
    private const string IdKey = "device.id";

    public DeviceIdentity()
    {
        Id = Preferences.Default.Get(IdKey, string.Empty);
        if (Id.Length == 0)
        {
            Id = Guid.NewGuid().ToString("N");
            Preferences.Default.Set(IdKey, Id);
        }

        // The PC name or the phone's name from its settings; the model if there is none.
        var name = DeviceInfo.Current.Name;
        Name = string.IsNullOrWhiteSpace(name) ? DeviceInfo.Current.Model : name;
    }

    public string Id { get; }

    public string Name { get; }
}
