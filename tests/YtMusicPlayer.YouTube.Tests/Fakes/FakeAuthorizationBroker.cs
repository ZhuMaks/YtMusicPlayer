using System.Web;
using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.YouTube.Tests.Fakes;

/// <summary>
/// Pretends the user signed in: answers with a code and the state taken from the sign-in page
/// address, as Google would.
/// </summary>
internal sealed class FakeAuthorizationBroker : IAuthorizationBroker
{
    public static readonly Uri Redirect = new("com.example.app:/oauth2redirect");

    /// <summary>When set, answers with this state instead of the requested one (a forged redirect).</summary>
    public string? OverrideState { get; init; }

    public Task<AuthorizationResponse> AuthorizeAsync(Func<Uri, Uri> buildAuthorizationUri, CancellationToken cancellationToken = default)
    {
        var page = buildAuthorizationUri(Redirect);
        var state = HttpUtility.ParseQueryString(page.Query)["state"]!;

        IReadOnlyDictionary<string, string> parameters = new Dictionary<string, string>
        {
            ["code"] = "the-code",
            ["state"] = OverrideState ?? state,
        };

        return Task.FromResult(new AuthorizationResponse(Redirect, parameters));
    }
}
