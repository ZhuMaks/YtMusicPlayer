using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer;

/// <summary>
/// Phone sign-in (<see cref="IAuthorizationBroker"/> for Android): Google's page opens in a Chrome
/// Custom Tab; after sign-in Google redirects to <c>com.ytmusicplayer.app:/oauth2redirect</c>,
/// Android hands that address to <see cref="WebAuthenticationCallbackActivity"/>, and MAUI's
/// <see cref="WebAuthenticator"/> returns its parameters (code, state).
/// </summary>
/// <remarks>
/// Google does not allow loopback redirects for mobile clients. Android OAuth clients use the
/// package name as the custom URI scheme; it has to be enabled in the client's "Advanced settings".
/// </remarks>
public sealed class WebAuthenticatorBroker : IAuthorizationBroker
{
    /// <summary>Custom URI scheme: the package name (ApplicationId in the .csproj).</summary>
    public const string CallbackScheme = "com.ytmusicplayer.app";

    /// <summary>Path part of the redirect address.</summary>
    public const string CallbackPath = "/oauth2redirect";

    private static readonly Uri s_redirectUri = new($"{CallbackScheme}:{CallbackPath}");

    public async Task<AuthorizationResponse> AuthorizeAsync(Func<Uri, Uri> buildAuthorizationUri, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(buildAuthorizationUri);

        var options = new WebAuthenticatorOptions
        {
            Url = buildAuthorizationUri(s_redirectUri),
            CallbackUrl = s_redirectUri,
        };

        // The tab is a UI action: start it on the main thread. WaitAsync lets the sign-in timeout
        // stop waiting even though WebAuthenticator itself cannot be cancelled.
        var result = await MainThread
            .InvokeOnMainThreadAsync(() => WebAuthenticator.Default.AuthenticateAsync(options))
            .WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        return new AuthorizationResponse(s_redirectUri, result.Properties);
    }
}
