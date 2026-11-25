namespace YtMusicPlayer.Core.Sync;

/// <summary>Why a sync failed, so the UI can say what the user can do about it.</summary>
public enum LibrarySyncError
{
    /// <summary>Anything else.</summary>
    Other,

    /// <summary>No connection; the next attempt will probably work.</summary>
    Network,

    /// <summary>The account did not allow access to the app's cloud storage; signing in again fixes it.</summary>
    PermissionMissing,

    /// <summary>The cloud API is turned off in the developer's project (a setup problem).</summary>
    ServiceDisabled,

    /// <summary>The cloud file was written by a newer version of the app.</summary>
    UnsupportedFormat,
}

/// <summary>A sync step failed for a known reason.</summary>
public sealed class LibrarySyncException : Exception
{
    public LibrarySyncException()
    {
    }

    public LibrarySyncException(string message)
        : base(message)
    {
    }

    public LibrarySyncException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public LibrarySyncException(LibrarySyncError error, string message)
        : base(message)
    {
        Error = error;
    }

    public LibrarySyncError Error { get; }
}
