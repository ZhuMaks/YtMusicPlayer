using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace YtMusicPlayer.YouTube.Auth;

/// <summary>The Google OAuth clients an invite unlocks: the raw JSON of each client file.</summary>
/// <param name="Desktop">The Desktop client file (<c>{"installed": ...}</c>), or null.</param>
/// <param name="Android">The Android client file (<c>{"android": {"client_id": ...}}</c>), or null.</param>
public sealed record InvitePayload(string? Desktop, string? Android)
{
    // The client files are not printed in logs.
    public override string ToString() => $"InvitePayload {{ Desktop = {(Desktop is null ? "none" : "***")}, Android = {(Android is null ? "none" : "***")} }}";
}

/// <summary>Why an invite could not be opened.</summary>
public sealed class InviteCodeException : Exception
{
    public InviteCodeException()
    {
    }

    public InviteCodeException(string message)
        : base(message)
    {
    }

    public InviteCodeException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>True when the code does not open the file (mistyped, or replaced by a newer code).</summary>
    public bool IsWrongCode { get; init; }
}

/// <summary>
/// Invite codes: the owner's Google OAuth client is published in the repository only encrypted, and
/// the code opens it. Someone without a code finds nothing usable; the owner gives the code to the
/// people who may sign in through their Google project.
/// </summary>
/// <remarks>
/// <para>A code is 20 random characters of Crockford's base32 (100 bits), shown as
/// <c>YTMP-XXXX-XXXX-XXXX-XXXX-XXXX</c>. Reading it is forgiving: case, dashes, spaces and the
/// prefix don't matter, and O / I / L read as 0 / 1 / 1.</para>
/// <para>File (JSON): PBKDF2-SHA256 with <see cref="Iterations"/> rounds turns the code and a
/// random salt into 64 bytes: an AES-256 key and an HMAC-SHA256 key. The client files are
/// encrypted with AES-256-CBC, then authenticated (encrypt-then-MAC) over a label, the round count,
/// the salt, the IV and the ciphertext, so a wrong code or a changed file is detected before
/// anything is decrypted. The slow key derivation makes guessing codes pointless on top of their
/// 100 bits. The same format is written by tools/YtMusicPlayer.InviteTool.</para>
/// </remarks>
public static class InviteCodes
{
    public const string Prefix = "YTMP";

    /// <summary>PBKDF2 rounds: about a tenth of a second per try on a phone.</summary>
    public const int Iterations = 310_000;

    public const int FormatVersion = 1;

    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int CodeLength = 20;
    private const int GroupLength = 4;
    private static readonly byte[] s_macLabel = Encoding.ASCII.GetBytes("ytmp-invite-v1");

    /// <summary>A new random code, e.g. YTMP-7K4Q-92XD-M3PA-WQ8F-1ZRT.</summary>
    public static string NewCode()
    {
        var characters = RandomNumberGenerator.GetItems<char>(Alphabet, CodeLength);
        var groups = Enumerable.Range(0, CodeLength / GroupLength).Select(i => new string(characters, i * GroupLength, GroupLength));
        return Prefix + "-" + string.Join("-", groups);
    }

    /// <summary>The 20 code characters, or null when the text is not a code.</summary>
    public static string? Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var characters = new StringBuilder(CodeLength);
        foreach (var c in text.Trim().ToUpperInvariant())
        {
            if (char.IsWhiteSpace(c) || c is '-' or '_' or '.')
            {
                continue;
            }

            characters.Append(c switch
            {
                'O' => '0',
                'I' or 'L' => '1',
                _ => c,
            });
        }

        var code = characters.ToString();
        if (code.StartsWith(Prefix, StringComparison.Ordinal) && code.Length == Prefix.Length + CodeLength)
        {
            code = code[Prefix.Length..];
        }

        return code.Length == CodeLength && code.All(c => Alphabet.Contains(c, StringComparison.Ordinal)) ? code : null;
    }

    /// <summary>Encrypts the client files with a code; returns the file's text.</summary>
    /// <exception cref="ArgumentException">The code is not a code.</exception>
    public static string Encrypt(InvitePayload payload, string code, int iterations = Iterations)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var normalized = Normalize(code) ?? throw new ArgumentException("Not an invite code.", nameof(code));

        var salt = RandomNumberGenerator.GetBytes(16);
        var iv = RandomNumberGenerator.GetBytes(16);
        var (encryptionKey, macKey) = DeriveKeys(normalized, salt, iterations);

        using var aes = Aes.Create();
        aes.Key = encryptionKey;
        var data = aes.EncryptCbc(SerializePayload(payload), iv, PaddingMode.PKCS7);
        var mac = Mac(macKey, iterations, salt, iv, data);

        using var output = new MemoryStream();
        using (var json = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteNumber("format", FormatVersion);
            json.WriteNumber("iterations", iterations);
            json.WriteString("salt", Convert.ToBase64String(salt));
            json.WriteString("iv", Convert.ToBase64String(iv));
            json.WriteString("data", Convert.ToBase64String(data));
            json.WriteString("mac", Convert.ToBase64String(mac));
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(output.ToArray());
    }

    /// <summary>Opens an invite file with a code.</summary>
    /// <exception cref="InviteCodeException">Not a code, the wrong code, or a damaged file.</exception>
    public static InvitePayload Decrypt(string fileText, string code)
    {
        var normalized = Normalize(code) ?? throw new InviteCodeException("Not an invite code.") { IsWrongCode = true };

        int iterations;
        byte[] salt, iv, data, mac;
        try
        {
            using var document = JsonDocument.Parse(fileText);
            var root = document.RootElement;
            if (root.GetProperty("format").GetInt32() > FormatVersion)
            {
                throw new InviteCodeException("The invite was made by a newer version of the app.");
            }

            iterations = root.GetProperty("iterations").GetInt32();
            salt = Convert.FromBase64String(root.GetProperty("salt").GetString() ?? string.Empty);
            iv = Convert.FromBase64String(root.GetProperty("iv").GetString() ?? string.Empty);
            data = Convert.FromBase64String(root.GetProperty("data").GetString() ?? string.Empty);
            mac = Convert.FromBase64String(root.GetProperty("mac").GetString() ?? string.Empty);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InviteCodeException("The invite file is damaged.", ex);
        }

        // Bounds against a tampered file asking for absurd work.
        if (iterations is < 10_000 or > 10_000_000 || salt.Length < 16 || iv.Length != 16 || data.Length == 0)
        {
            throw new InviteCodeException("The invite file is damaged.");
        }

        var (encryptionKey, macKey) = DeriveKeys(normalized, salt, iterations);
        if (!CryptographicOperations.FixedTimeEquals(mac, Mac(macKey, iterations, salt, iv, data)))
        {
            throw new InviteCodeException("The code does not open the invite.") { IsWrongCode = true };
        }

        try
        {
            using var aes = Aes.Create();
            aes.Key = encryptionKey;
            return DeserializePayload(aes.DecryptCbc(data, iv, PaddingMode.PKCS7));
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InviteCodeException("The invite file is damaged.", ex);
        }
    }

    private static (byte[] EncryptionKey, byte[] MacKey) DeriveKeys(string normalizedCode, byte[] salt, int iterations)
    {
        var keys = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(normalizedCode), salt, iterations, HashAlgorithmName.SHA256, 64);
        return (keys[..32], keys[32..]);
    }

    private static byte[] Mac(byte[] macKey, int iterations, byte[] salt, byte[] iv, byte[] data)
    {
        var rounds = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(rounds, iterations);
        using var hmac = new HMACSHA256(macKey);
        hmac.TransformBlock(s_macLabel, 0, s_macLabel.Length, null, 0);
        hmac.TransformBlock(rounds, 0, rounds.Length, null, 0);
        hmac.TransformBlock(salt, 0, salt.Length, null, 0);
        hmac.TransformBlock(iv, 0, iv.Length, null, 0);
        hmac.TransformFinalBlock(data, 0, data.Length);
        return hmac.Hash!;
    }

    private static byte[] SerializePayload(InvitePayload payload)
    {
        using var output = new MemoryStream();
        using (var json = new Utf8JsonWriter(output))
        {
            json.WriteStartObject();
            if (payload.Desktop is not null)
            {
                json.WriteString("desktop", payload.Desktop);
            }

            if (payload.Android is not null)
            {
                json.WriteString("android", payload.Android);
            }

            json.WriteEndObject();
        }

        return output.ToArray();
    }

    private static InvitePayload DeserializePayload(byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes);
        var root = document.RootElement;
        string? Read(string name) => root.TryGetProperty(name, out var value) ? value.GetString() : null;
        return new InvitePayload(Read("desktop"), Read("android"));
    }
}
