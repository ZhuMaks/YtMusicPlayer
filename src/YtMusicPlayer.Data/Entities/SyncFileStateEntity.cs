namespace YtMusicPlayer.Data.Entities;

/// <summary>What this device knew about a cloud sync file after its last sync (see Core's SyncFileState).</summary>
public sealed class SyncFileStateEntity
{
    /// <summary>Google account id: another account has its own cloud files.</summary>
    public required string AccountId { get; set; }

    public required string Name { get; set; }

    public long RemoteVersion { get; set; }

    public required string Fingerprint { get; set; }
}
