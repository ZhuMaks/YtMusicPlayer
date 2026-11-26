namespace YtMusicPlayer.Core.Models;

/// <summary>Where a playlist comes from.</summary>
public enum PlaylistSource
{
    /// <summary>Created by the user inside the app and stored locally.</summary>
    Local,

    /// <summary>Imported from the user's YouTube account.</summary>
    YouTube,

    /// <summary>Generated automatically (Daily Mix, Discover Mix, ...).</summary>
    Generated,

    /// <summary>A public YouTube playlist made by someone else (found by search or on the home page).</summary>
    Community,
}
