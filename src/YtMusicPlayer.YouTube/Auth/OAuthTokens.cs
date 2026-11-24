using System.Text.Json;

namespace YtMusicPlayer.YouTube.Auth;

/// <summary>Tokens issued by Google after sign-in.</summary>
/// <param name="AccessToken">Short-lived (about 1 hour) token sent with every API call.</param>
/// <param name="RefreshToken">Long-lived token used to get new access tokens without the browser.</param>
/// <param name="ExpiresAt">When <paramref name="AccessToken"/> stops working.</param>
public sealed record OAuthTokens(string AccessToken, string? RefreshToken, DateTimeOffset ExpiresAt)
{
    // Refresh a little early so a token never expires in the middle of a request.
    private static readonly TimeSpan s_expiryMargin = TimeSpan.FromMinutes(1);

    /// <summary>True when the access token is expired or about to expire.</summary>
    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt - s_expiryMargin;

    /// <summary>Serializes the tokens for secure storage.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, GoogleJsonContext.Default.OAuthTokens);

    /// <summary>Restores tokens saved with <see cref="ToJson"/>; null if the text is not valid.</summary>
    public static OAuthTokens? FromJson(string json)
    {
        try
        {
            var tokens = JsonSerializer.Deserialize(json, GoogleJsonContext.Default.OAuthTokens);
            return string.IsNullOrEmpty(tokens?.AccessToken) ? null : tokens;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public override string ToString() => $"OAuthTokens {{ ExpiresAt = {ExpiresAt:O}, AccessToken = *** }}";
}
