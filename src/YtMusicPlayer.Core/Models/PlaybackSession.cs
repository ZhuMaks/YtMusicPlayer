namespace YtMusicPlayer.Core.Models;

/// <summary>
/// What a device was playing: the current track and what was queued after it, and where it stopped.
/// Every device keeps its own session; another device can continue from it.
/// </summary>
/// <param name="DeviceId">Random id of the device (see <c>IDeviceIdentity</c>).</param>
/// <param name="DeviceName">Name shown to the user, e.g. "Pixel 7" or the PC name.</param>
/// <param name="Tracks">The current track first, then the queue after it.</param>
/// <param name="Position">Position in the first track.</param>
/// <param name="UpdatedAt">When the device last played or paused.</param>
public sealed record PlaybackSession(string DeviceId, string DeviceName, IReadOnlyList<Track> Tracks, TimeSpan Position, DateTimeOffset UpdatedAt);
