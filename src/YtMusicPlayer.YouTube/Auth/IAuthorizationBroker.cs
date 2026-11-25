namespace YtMusicPlayer.YouTube.Auth;

/// <summary>What Google sent to the redirect address after the sign-in page.</summary>
/// <param name="RedirectUri">The redirect address that was used; the code exchange must send it again.</param>
/// <param name="Parameters">Query parameters of the redirect: <c>code</c> and <c>state</c>, or <c>error</c>.</param>
public sealed record AuthorizationResponse(Uri RedirectUri, IReadOnlyDictionary<string, string> Parameters);

/// <summary>
/// Shows Google's sign-in page and brings the redirect back to the app. How depends on the platform
/// (Strategy pattern): a desktop app listens on a loopback port (<see cref="LoopbackAuthorizationBroker"/>),
/// a phone app receives a custom URI scheme through the system browser tab.
/// </summary>
public interface IAuthorizationBroker
{
    /// <param name="buildAuthorizationUri">
    /// Builds the sign-in page address for a redirect address; the broker knows its redirect address
    /// only when it starts (a loopback port is picked at that moment).
    /// </param>
    /// <param name="cancellationToken">Cancels waiting for the user.</param>
    Task<AuthorizationResponse> AuthorizeAsync(Func<Uri, Uri> buildAuthorizationUri, CancellationToken cancellationToken = default);
}
