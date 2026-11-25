namespace YtMusicPlayer.YouTube.Auth;

/// <summary>
/// Desktop sign-in: opens the Google page in the system browser and receives the redirect on
/// http://127.0.0.1:{port}/ (RFC 8252). Google allows loopback redirects for desktop clients only.
/// </summary>
public sealed class LoopbackAuthorizationBroker : IAuthorizationBroker
{
    private readonly IExternalBrowser _browser;

    public LoopbackAuthorizationBroker(IExternalBrowser browser)
    {
        _browser = browser;
    }

    public async Task<AuthorizationResponse> AuthorizeAsync(Func<Uri, Uri> buildAuthorizationUri, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(buildAuthorizationUri);

        using var listener = new LoopbackRedirectListener();
        await _browser.OpenAsync(buildAuthorizationUri(listener.RedirectUri), cancellationToken).ConfigureAwait(false);
        var parameters = await listener.WaitForCallbackAsync(cancellationToken).ConfigureAwait(false);
        return new AuthorizationResponse(listener.RedirectUri, parameters);
    }
}
