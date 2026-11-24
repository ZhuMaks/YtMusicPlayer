using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Abstractions;

/// <summary>Signs the user in to their account and hands out access tokens for API calls.</summary>
public interface IAuthService
{
    /// <summary>Raised after the user signs in or out. May be raised on a background thread.</summary>
    event EventHandler? SignInStateChanged;

    /// <summary>False when the app has no OAuth client configured, so sign-in is impossible.</summary>
    bool IsConfigured { get; }

    /// <summary>The signed-in user, or null.</summary>
    UserProfile? CurrentUser { get; }

    /// <summary>True when a user is signed in.</summary>
    bool IsSignedIn { get; }

    /// <summary>Signs in silently with tokens saved by a previous session.</summary>
    /// <returns>True if a saved session was restored.</returns>
    Task<bool> TryRestoreSessionAsync(CancellationToken cancellationToken = default);

    /// <summary>Starts the interactive sign-in (opens the system browser).</summary>
    Task<UserProfile> SignInAsync(CancellationToken cancellationToken = default);

    /// <summary>Signs out and deletes the saved tokens.</summary>
    Task SignOutAsync(CancellationToken cancellationToken = default);

    /// <summary>Returns a valid access token, refreshing it when it has expired.</summary>
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default);
}
