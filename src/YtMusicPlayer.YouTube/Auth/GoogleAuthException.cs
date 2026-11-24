namespace YtMusicPlayer.YouTube.Auth;

/// <summary>Google rejected a sign-in or token request.</summary>
public sealed class GoogleAuthException : Exception
{
    public GoogleAuthException()
        : this("unknown_error", "Google sign-in failed.")
    {
    }

    public GoogleAuthException(string message)
        : this("unknown_error", message)
    {
    }

    public GoogleAuthException(string message, Exception innerException)
        : base(message, innerException)
    {
        Error = "unknown_error";
    }

    public GoogleAuthException(string error, string? message)
        : base(message ?? error)
    {
        Error = error;
    }

    /// <summary>OAuth error code, e.g. "invalid_grant" or "access_denied".</summary>
    public string Error { get; }

    /// <summary>
    /// The refresh token is no longer valid (revoked by the user, password changed, or the
    /// 7-day limit of Google Cloud apps in "Testing" status). The user must sign in again.
    /// </summary>
    public bool IsInvalidGrant => Error == "invalid_grant";
}
