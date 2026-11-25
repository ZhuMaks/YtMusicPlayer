namespace YtMusicPlayer.YouTube.Drive;

// DTOs for the Google Drive API v3 (only the fields the app asks for).

/// <summary>Response of files.list.</summary>
internal sealed record DriveFileList(IReadOnlyList<DriveFile>? Files);

/// <summary>A file in Drive (with fields=id only the id is returned).</summary>
internal sealed record DriveFile(string? Id);

/// <summary>Metadata sent when a file is created: its name and folder.</summary>
internal sealed record DriveFileMetadata(string Name, IReadOnlyList<string> Parents);
