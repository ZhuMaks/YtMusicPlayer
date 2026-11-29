using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube.Auth;

/// <summary>
/// Google sign-in for installed apps: authorization code flow + PKCE.
/// Keeps the tokens in memory and in <see cref="ITokenStore"/>, and refreshes them when needed.
/// </summary>
/// <remarks>
/// Flow: the broker shows the Google page → the user signs in there → Google redirects with
/// ?code=... (to a loopback port on desktop, to a custom URI scheme on a phone) → the app exchanges
/// the code (+ PKCE verifier) for tokens. Only the broker differs between platforms.
/// </remarks>
public sealed class GoogleAuthService : IAuthService, IDisposable
{
    // How long the user may take to finish signing in in the browser.
    private static readonly TimeSpan s_signInTimeout = TimeSpan.FromMinutes(5);

    private GoogleOAuthClient? _client;
    private readonly ITokenStore _store;
    private readonly IAuthorizationBroker _broker;
    private readonly TimeProvider _time;

    // Several API calls may need a token at the same moment: only one of them refreshes it.
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    private OAuthTokens? _tokens;

    /// <param name="client">OAuth client, or null when the app has no Google client configured.</param>
    /// <param name="store">Persistent token storage.</param>
    /// <param name="broker">Shows the sign-in page and brings back the redirect.</param>
    /// <param name="time">Clock (replaceable in tests).</param>
    public GoogleAuthService(GoogleOAuthClient? client, ITokenStore store, IAuthorizationBroker broker, TimeProvider time)
    {
        _client = client;
        _store = store;
        _broker = broker;
        _time = time;
    }

    public event EventHandler? SignInStateChanged;

    public bool IsConfigured => _client is not null;

    /// <summary>
    /// Switches to another OAuth client (another Google Cloud project), or to none. Tokens belong to
    /// the client that issued them, so the current session ends on this device (without revoking
    /// it: the other client could not). Listeners hear it through <see cref="SignInStateChanged"/>.
    /// </summary>
    public async Task UseClientAsync(GoogleOAuthClient? client, CancellationToken cancellationToken = default)
    {
        await _tokenLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _client = client;
        }
        finally
        {
            _tokenLock.Release();
        }

        await ForgetAsync(cancellationToken).ConfigureAwait(false);
        SignInStateChanged?.Invoke(this, EventArgs.Empty);
    }

    public UserProfile? CurrentUser { get; private set; }

    public bool IsSignedIn => CurrentUser is not null;

    public async Task<bool> TryRestoreSessionAsync(CancellationToken cancellationToken = default)
    {
        if (_client is null || IsSignedIn)
        {
            return IsSignedIn;
        }

        var saved = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (saved is null)
        {
            return false;
        }

        await SetTokensAsync(saved, persist: false, cancellationToken).ConfigureAwait(false);
        try
        {
            var accessToken = await GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
            SetUser(await _client.GetUserProfileAsync(accessToken, cancellationToken).ConfigureAwait(false));
            return true;
        }
        catch (GoogleAuthException)
        {
            // Saved session is dead (revoked or expired): forget it, the user signs in again.
            await ForgetAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }
        catch (HttpRequestException)
        {
            // Offline: keep the tokens, a later call can still restore the session.
            return false;
        }
    }

    public async Task<UserProfile> SignInAsync(CancellationToken cancellationToken = default)
    {
        var client = _client ?? throw new InvalidOperationException("Google sign-in is not configured.");

        var verifier = Pkce.CreateVerifier();
        var state = Pkce.CreateState();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_signInTimeout);
        var response = await _broker
            .AuthorizeAsync(redirectUri => client.BuildAuthorizationUri(redirectUri, state, Pkce.CreateChallenge(verifier)), timeout.Token)
            .ConfigureAwait(false);
        var query = response.Parameters;

        if (query.TryGetValue("error", out var error))
        {
            // "access_denied" = the user pressed Cancel on the Google page.
            throw new GoogleAuthException(error, error == "access_denied" ? "Sign-in was cancelled." : $"Google returned an error: {error}.");
        }

        // The state must be exactly the one we sent: otherwise the redirect did not come from our request.
        if (!query.TryGetValue("state", out var returnedState) || !string.Equals(returnedState, state, StringComparison.Ordinal))
        {
            throw new GoogleAuthException("invalid_state", "The sign-in response does not match the request.");
        }

        if (!query.TryGetValue("code", out var code) || code.Length == 0)
        {
            throw new GoogleAuthException("missing_code", "Google did not return an authorization code.");
        }

        var tokens = await client.ExchangeCodeAsync(code, verifier, response.RedirectUri, cancellationToken).ConfigureAwait(false);
        var profile = await client.GetUserProfileAsync(tokens.AccessToken, cancellationToken).ConfigureAwait(false);

        await SetTokensAsync(tokens, persist: true, cancellationToken).ConfigureAwait(false);
        SetUser(profile);
        return profile;
    }

    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        var tokens = _tokens;
        await ForgetAsync(cancellationToken).ConfigureAwait(false);

        if (_client is null || tokens is null)
        {
            return;
        }

        try
        {
            // Revoking the refresh token also invalidates the access tokens issued with it.
            await _client.RevokeAsync(tokens.RefreshToken ?? tokens.AccessToken, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            // Offline: the tokens are already deleted from this device; nothing else to do.
        }
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        var client = _client ?? throw new InvalidOperationException("Google sign-in is not configured.");

        await _tokenLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var tokens = _tokens ?? throw new InvalidOperationException("The user is not signed in.");
            if (!tokens.IsExpired(_time.GetUtcNow()))
            {
                return tokens.AccessToken;
            }

            if (tokens.RefreshToken is null)
            {
                throw new GoogleAuthException("invalid_grant", "The session has expired. Please sign in again.");
            }

            var refreshed = await client.RefreshAsync(tokens.RefreshToken, cancellationToken).ConfigureAwait(false);
            _tokens = refreshed;
            await _store.SaveAsync(refreshed, cancellationToken).ConfigureAwait(false);
            return refreshed.AccessToken;
        }
        catch (GoogleAuthException ex) when (ex.IsInvalidGrant)
        {
            // Can't refresh any more: drop the session (outside the lock, see below) and report it.
            _tokens = null;
            throw;
        }
        finally
        {
            _tokenLock.Release();

            // ForgetAsync takes the lock itself, so it runs only after the lock was released.
            if (_tokens is null && IsSignedIn)
            {
                await ForgetAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    public void Dispose() => _tokenLock.Dispose();

    private async Task SetTokensAsync(OAuthTokens tokens, bool persist, CancellationToken cancellationToken)
    {
        await _tokenLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _tokens = tokens;
            if (persist)
            {
                await _store.SaveAsync(tokens, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private async Task ForgetAsync(CancellationToken cancellationToken)
    {
        await _tokenLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _tokens = null;
            await _store.ClearAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _tokenLock.Release();
        }

        SetUser(null);
    }

    private void SetUser(UserProfile? user)
    {
        if (CurrentUser == user)
        {
            return;
        }

        CurrentUser = user;
        SignInStateChanged?.Invoke(this, EventArgs.Empty);
    }
}
