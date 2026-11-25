namespace YtMusicPlayer.YouTube.Drive;

// DTOs for the Google Drive API v3 (only the fields the app asks for).

/// <summary>Response of files.list.</summary>
internal sealed record DriveFileList(string? NextPageToken, IReadOnlyList<DriveFile>? Files);

/// <summary>A file in Drive. Drive sends the version as a string (it is a 64-bit number).</summary>
internal sealed record DriveFile(string? Id, string? Name, string? Version);

/// <summary>Metadata sent when a file is created: its name and folder.</summary>
internal sealed record DriveFileMetadata(string Name, IReadOnlyList<string> Parents);
