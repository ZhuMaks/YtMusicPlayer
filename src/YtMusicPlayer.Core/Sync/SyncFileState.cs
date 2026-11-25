namespace YtMusicPlayer.Core.Sync;

/// <summary>
/// What this device knows about a cloud file since its last sync: the file's version then, and a
/// fingerprint of the local data then. If neither changed, the file is skipped (no download, no upload).
/// </summary>
/// <param name="Name">File name, see <see cref="SyncFiles"/>.</param>
/// <param name="RemoteVersion">The cloud's version number of the file (it grows with every change).</param>
/// <param name="Fingerprint">Hash of the library file content, or the number of local plays of a month.</param>
public sealed record SyncFileState(string Name, long RemoteVersion, string Fingerprint);
