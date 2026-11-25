using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube.Auth;

/// <summary>Low-level calls to Google's OAuth 2.0 endpoints (no state, easy to test).</summary>
public sealed class GoogleOAuthClient
{
    /// <summary>
    /// Requested permissions: basic profile, read-only access to YouTube, and the app's own hidden
    /// folder on Google Drive (library sync). Least privilege: the app never asks to change anything
    /// on YouTube, and can't see the user's Drive files.
    /// </summary>
    public const string Scopes = "openid email profile https://www.googleapis.com/auth/youtube.readonly https://www.googleapis.com/auth/drive.appdata";

    private static readonly Uri s_authorizeEndpoint = new("https://accounts.google.com/o/oauth2/v2/auth");
    private static readonly Uri s_tokenEndpoint = new("https://oauth2.googleapis.com/token");
    private static readonly Uri s_revokeEndpoint = new("https://oauth2.googleapis.com/revoke");
    private static readonly Uri s_userInfoEndpoint = new("https://openidconnect.googleapis.com/v1/userinfo");

    private readonly HttpClient _http;
    private readonly GoogleClientSecrets _secrets;
    private readonly TimeProvider _time;

    public GoogleOAuthClient(HttpClient http, GoogleClientSecrets secrets, TimeProvider time)
    {
        _http = http;
        _secrets = secrets;
        _time = time;
    }

    /// <summary>Builds the Google sign-in page URL that is opened in the browser.</summary>
    public Uri BuildAuthorizationUri(Uri redirectUri, string state, string codeChallenge)
    {
        ArgumentNullException.ThrowIfNull(redirectUri);

        var query = new StringBuilder()
            .Append("client_id=").Append(Uri.EscapeDataString(_secrets.ClientId))
            .Append("&redirect_uri=").Append(Uri.EscapeDataString(redirectUri.ToString()))
            .Append("&response_type=code")
            .Append("&scope=").Append(Uri.EscapeDataString(Scopes))
            .Append("&code_challenge=").Append(Uri.EscapeDataString(codeChallenge))
            .Append("&code_challenge_method=S256")
            .Append("&state=").Append(Uri.EscapeDataString(state))
            // offline = also return a refresh token, so the user stays signed in after a restart.
            .Append("&access_type=offline")
            .Append("&prompt=").Append(Uri.EscapeDataString("select_account consent"));

        return new UriBuilder(s_authorizeEndpoint) { Query = query.ToString() }.Uri;
    }

    /// <summary>Exchanges the authorization code from the redirect for tokens.</summary>
    public Task<OAuthTokens> ExchangeCodeAsync(string code, string codeVerifier, Uri redirectUri, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(redirectUri);

        return RequestTokensAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["code_verifier"] = codeVerifier,
                ["redirect_uri"] = redirectUri.ToString(),
            },
            previousRefreshToken: null,
            cancellationToken);
    }

    /// <summary>Gets a new access token with the refresh token (no browser involved).</summary>
    public Task<OAuthTokens> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default) =>
        RequestTokensAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken,
            },
            // Google usually does not send a new refresh token on refresh: keep the old one.
            previousRefreshToken: refreshToken,
            cancellationToken);

    /// <summary>Revokes a token so it can no longer be used (sign-out).</summary>
    public async Task RevokeAsync(string token, CancellationToken cancellationToken = default)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = token });
        using var response = await _http.PostAsync(s_revokeEndpoint, content, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns the profile of the user the access token belongs to.</summary>
    public async Task<UserProfile> GetUserProfileAsync(string accessToken, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, s_userInfoEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var info = await response.Content
            .ReadFromJsonAsync(GoogleJsonContext.Default.UserInfoResponse, cancellationToken)
            .ConfigureAwait(false);

        if (info?.Sub is null)
        {
            throw new GoogleAuthException("invalid_userinfo", "Google returned an empty user profile.");
        }

        return new UserProfile(info.Sub, info.Name ?? info.Email ?? "Google user", info.Email, info.Picture);
    }

    private async Task<OAuthTokens> RequestTokensAsync(
        Dictionary<string, string> form,
        string? previousRefreshToken,
        CancellationToken cancellationToken)
    {
        // Client credentials: a desktop client has a secret, a mobile (Android) client has none
        // and is protected by PKCE alone.
        form["client_id"] = _secrets.ClientId;
        if (_secrets.ClientSecret is { } secret)
        {
            form["client_secret"] = secret;
        }

        using var content = new FormUrlEncodedContent(form);
        using var response = await _http.PostAsync(s_tokenEndpoint, content, cancellationToken).ConfigureAwait(false);

        // Errors also come as JSON ({"error":"invalid_grant",...}), so read the body either way.
        var body = await response.Content
            .ReadFromJsonAsync(GoogleJsonContext.Default.TokenResponse, cancellationToken)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode || body?.AccessToken is null)
        {
            throw new GoogleAuthException(
                body?.Error ?? $"http_{(int)response.StatusCode}",
                body?.ErrorDescription ?? $"Token request failed ({(int)response.StatusCode}).");
        }

        return new OAuthTokens(
            body.AccessToken,
            body.RefreshToken ?? previousRefreshToken,
            _time.GetUtcNow().AddSeconds(body.ExpiresIn));
    }
}
