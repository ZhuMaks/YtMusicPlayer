namespace YtMusicPlayer.Core.Abstractions;

/// <summary>App settings that follow the user to every device (per-device ones stay in local preferences).</summary>
public interface ISettingsRepository
{
    /// <summary>The value, or null if it was never set.</summary>
    Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Stores a value (nothing happens if it is already the same).</summary>
    Task SetAsync(string key, string value, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores a value from an older app version, only if the key has no value yet. It is dated long ago,
    /// so a value already synced from another device wins over it.
    /// </summary>
    Task SetIfMissingAsync(string key, string value, CancellationToken cancellationToken = default);
}
