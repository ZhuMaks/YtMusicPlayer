using System.Text.Json;

namespace YtMusicPlayer.YouTube.Auth;

/// <summary>Credentials of a Google Cloud OAuth client: "Desktop app" or "Android".</summary>
/// <remarks>
/// Google does not treat the secret of an installed app as confidential (every copy of the app
/// contains it), and security comes from PKCE; Android clients have no secret at all. The file
/// still must never be committed to a public repository: each developer creates their own client
/// and keeps it in a git-ignored file.
/// </remarks>
/// <param name="ClientId">OAuth client id ("....apps.googleusercontent.com").</param>
/// <param name="ClientSecret">OAuth client secret; null for an Android client.</param>
public sealed record GoogleClientSecrets(string ClientId, string? ClientSecret)
{
    /// <summary>
    /// Reads the client file: the JSON downloaded from Google Cloud for a Desktop client
    /// (<c>{"installed": {"client_id", "client_secret", ...}}</c>), or, for an Android client,
    /// which Google gives no file for, <c>{"android": {"client_id": "..."}}</c>.
    /// </summary>
    /// <exception cref="FormatException">The file is neither.</exception>
    public static GoogleClientSecrets Parse(Stream json)
    {
        ArgumentNullException.ThrowIfNull(json);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        // Android client: an id only.
        if (root.TryGetProperty("android", out var android))
        {
            var androidId = android.TryGetProperty("client_id", out var androidIdElement) ? androidIdElement.GetString() : null;
            if (string.IsNullOrWhiteSpace(androidId))
            {
                throw new FormatException("The \"android\" section must contain a client_id.");
            }

            return new GoogleClientSecrets(androidId, ClientSecret: null);
        }

        // Desktop clients are stored under "installed"; "web" clients cannot use loopback redirects.
        if (!root.TryGetProperty("installed", out var section)
            || !section.TryGetProperty("client_id", out var idElement)
            || !section.TryGetProperty("client_secret", out var secretElement))
        {
            throw new FormatException(
                "Expected a Google OAuth client file of type \"Desktop app\" (\"installed\" section) or an \"android\" section.");
        }

        var clientId = idElement.GetString();
        var clientSecret = secretElement.GetString();
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            throw new FormatException("client_id and client_secret must not be empty.");
        }

        return new GoogleClientSecrets(clientId, clientSecret);
    }

    // Records print all their properties in ToString(); hide the secret so it never lands in logs.
    public override string ToString() => $"GoogleClientSecrets {{ ClientId = {ClientId}, ClientSecret = *** }}";
}
