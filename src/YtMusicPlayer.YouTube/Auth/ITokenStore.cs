namespace YtMusicPlayer.YouTube.Auth;

/// <summary>Keeps OAuth tokens between app launches. The app implements it with secure OS storage.</summary>
public interface ITokenStore
{
    /// <summary>Returns the saved tokens, or null.</summary>
    Task<OAuthTokens?> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>Saves (replaces) the tokens.</summary>
    Task SaveAsync(OAuthTokens tokens, CancellationToken cancellationToken = default);

    /// <summary>Deletes the saved tokens.</summary>
    Task ClearAsync(CancellationToken cancellationToken = default);
}
