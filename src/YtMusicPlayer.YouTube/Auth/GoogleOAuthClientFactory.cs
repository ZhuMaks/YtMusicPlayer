namespace YtMusicPlayer.YouTube.Auth;

/// <summary>Makes the <see cref="GoogleOAuthClient"/> of a Google Cloud project's OAuth client.</summary>
public sealed class GoogleOAuthClientFactory(HttpClient http, TimeProvider time)
{
    public GoogleOAuthClient Create(GoogleClientSecrets secrets) => new(http, secrets, time);
}
