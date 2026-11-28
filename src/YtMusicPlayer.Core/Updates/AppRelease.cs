namespace YtMusicPlayer.Core.Updates;

/// <summary>A published version of the app (a GitHub release).</summary>
/// <param name="Version">The version from the release tag ("v1.2.0" is 1.2.0).</param>
/// <param name="PageUrl">The release page (notes and all files).</param>
/// <param name="Assets">The files to download (an .apk for Android, an installer for Windows).</param>
public sealed record AppRelease(Version Version, Uri PageUrl, IReadOnlyList<ReleaseAsset> Assets);

/// <summary>One downloadable file of a release.</summary>
public sealed record ReleaseAsset(string Name, Uri DownloadUrl);
