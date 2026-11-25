namespace YtMusicPlayer.Core.Abstractions;

/// <summary>This device, as other devices of the same user see it.</summary>
public interface IDeviceIdentity
{
    /// <summary>Random id created once per installation.</summary>
    string Id { get; }

    /// <summary>Human-readable name ("Pixel 7", the PC name).</summary>
    string Name { get; }
}
