namespace YtMusicPlayer.Core.Updates;

/// <summary>Which platform's file a release offers for download.</summary>
public enum UpdatePlatform
{
    Android,
    Windows,
}

/// <summary>
/// Tells whether a newer version of the app has been published, and which file to download.
/// </summary>
/// <remarks>
/// Why it matters for this app in particular: YouTube changes its pages and players every so often,
/// and then playback stops working until a new version of the app adapts. Without a hint people
/// only see that music no longer plays and don't know a fix is already out.
/// </remarks>
public sealed class UpdateChecker
{
    private readonly IReleaseSource _source;
    private readonly Version _current;

    /// <param name="source">Where the releases are published.</param>
    /// <param name="currentVersion">The version of this build.</param>
    public UpdateChecker(IReleaseSource source, Version currentVersion)
    {
        _source = source;
        _current = Normalize(currentVersion);
    }

    /// <summary>The newest release if it is newer than this build; otherwise null.</summary>
    public async Task<AppRelease?> FindNewerAsync(CancellationToken cancellationToken = default)
    {
        var latest = await _source.GetLatestAsync(cancellationToken).ConfigureAwait(false);
        return latest is not null && Normalize(latest.Version) > _current ? latest : null;
    }

    /// <summary>The version in a release tag: "v1.2.0", "1.2", "V2.0.1"; null for anything else.</summary>
    public static Version? ParseTag(string? tag)
    {
        var text = tag?.Trim().TrimStart('v', 'V');
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        // "1.2.0-beta" or "1.2.0+build": the version is the part before.
        var end = text.IndexOfAny(['-', '+', ' ']);
        if (end >= 0)
        {
            text = text[..end];
        }

        return Version.TryParse(text.Contains('.', StringComparison.Ordinal) ? text : text + ".0", out var version)
            ? Normalize(version)
            : null;
    }

    /// <summary>The file for <paramref name="platform"/>, or null (then the release page is offered).</summary>
    public static ReleaseAsset? AssetFor(AppRelease release, UpdatePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(release);
        return platform switch
        {
            UpdatePlatform.Android => release.Assets.FirstOrDefault(a => HasExtension(a, ".apk")),
            _ => release.Assets.FirstOrDefault(a => HasExtension(a, ".msix") || HasExtension(a, ".exe"))
                ?? release.Assets.FirstOrDefault(a => HasExtension(a, ".zip") && a.Name.Contains("win", StringComparison.OrdinalIgnoreCase)),
        };
    }

    private static bool HasExtension(ReleaseAsset asset, string extension) =>
        asset.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);

    // 1.2 and 1.2.0 are the same version (System.Version would call 1.2.0 newer).
    private static Version Normalize(Version v) =>
        new(v.Major, Math.Max(v.Minor, 0), Math.Max(v.Build, 0));
}
