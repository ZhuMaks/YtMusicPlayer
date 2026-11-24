using System.Text.Json;

namespace YtMusicPlayer.YouTube.Auth;

/// <summary>Credentials of a Google Cloud OAuth client of type "Desktop app".</summary>
/// <remarks>
/// Google does not treat the secret of an installed app as confidential (every copy of the app
/// contains it), and security comes from PKCE. It still must never be committed to a public
/// repository: each developer creates their own client and keeps it in a git-ignored file.
/// </remarks>
/// <param name="ClientId">OAuth client id ("....apps.googleusercontent.com").</param>
/// <param name="ClientSecret">OAuth client secret.</param>
public sealed record GoogleClientSecrets(string ClientId, string ClientSecret)
{
    /// <summary>Reads the JSON file downloaded from Google Cloud ("Download JSON").</summary>
    /// <exception cref="FormatException">The file is not a Desktop app client file.</exception>
    public static GoogleClientSecrets Parse(Stream json)
    {
        ArgumentNullException.ThrowIfNull(json);

        using var document = JsonDocument.Parse(json);

        // Desktop clients are stored under "installed"; "web" clients cannot use loopback redirects.
        if (!document.RootElement.TryGetProperty("installed", out var section)
            || !section.TryGetProperty("client_id", out var idElement)
            || !section.TryGetProperty("client_secret", out var secretElement))
        {
            throw new FormatException(
                "Expected a Google OAuth client file of type \"Desktop app\" with an \"installed\" section.");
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
