using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace YtMusicPlayer.YouTube.Auth;

/// <summary>
/// PKCE (RFC 7636): proves that the app that started the sign-in is the same app that redeems
/// the authorization code, so a code stolen from the redirect is useless to an attacker.
/// </summary>
public static class Pkce
{
    /// <summary>Creates a random code verifier (43 URL-safe characters).</summary>
    public static string CreateVerifier() => RandomUrlSafeString(32);

    /// <summary>Creates the S256 code challenge: BASE64URL(SHA256(verifier)).</summary>
    public static string CreateChallenge(string verifier)
    {
        ArgumentException.ThrowIfNullOrEmpty(verifier);
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        return Base64Url.EncodeToString(hash);
    }

    /// <summary>Creates a random "state" value that protects the redirect against CSRF.</summary>
    public static string CreateState() => RandomUrlSafeString(16);

    // Cryptographically secure random bytes, never System.Random, for security values.
    private static string RandomUrlSafeString(int byteCount)
    {
        Span<byte> bytes = stackalloc byte[byteCount];
        RandomNumberGenerator.Fill(bytes);
        return Base64Url.EncodeToString(bytes);
    }
}
