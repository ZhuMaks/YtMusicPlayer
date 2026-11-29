using System.Diagnostics;
using System.Text;
using System.Text.Json;
using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.Services;

/// <summary>Where the Google OAuth client used for sign-in comes from.</summary>
public enum GoogleClientSource
{
    /// <summary>None: sign-in is not possible until a project is set up.</summary>
    None,

    /// <summary>Built into this build from the developer's local file (builds from Visual Studio).</summary>
    BuiltIn,

    /// <summary>Opened with an invite code from the owner of the project.</summary>
    Invite,

    /// <summary>The user's own Google Cloud project.</summary>
    OwnProject,
}

/// <summary>
/// Which Google Cloud project the app signs in through. Public releases carry none: the owner's
/// project is opened with an invite code (see <see cref="InviteCodes"/>), anyone else sets up
/// their own. The chosen client is kept in the app's private folder, so it is entered once per
/// device.
/// </summary>
public sealed class GoogleClientSetup
{
    /// <summary>The owner's client, encrypted; an invite code opens it.</summary>
    public static readonly Uri InviteFileUrl = new("https://raw.githubusercontent.com/ZhuMaks/YtMusicPlayer/main/invite/google-client.enc");

    /// <summary>How to create your own project (README).</summary>
    public static readonly Uri GuideUrl = new("https://github.com/ZhuMaks/YtMusicPlayer#google-sign-in-setup-optional");

    private static readonly string s_path = Path.Combine(FileSystem.AppDataDirectory, "google-client.json");

    private readonly GoogleAuthService _auth;
    private readonly GoogleOAuthClientFactory _clients;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };

    public GoogleClientSetup(GoogleAuthService auth, GoogleOAuthClientFactory clients)
    {
        _auth = auth;
        _clients = clients;
        Source = Initial.Source;
    }

    /// <summary>Raised after the project changed.</summary>
    public event EventHandler? Changed;

    public GoogleClientSource Source { get; private set; }

    /// <summary>The client to start with, read before the services are built (see MauiProgram).</summary>
    public static (GoogleClientSecrets? Secrets, GoogleClientSource Source) Initial { get; } = LoadInitial();

    /// <summary>Opens the owner's project with an invite code (downloads the encrypted file).</summary>
    /// <exception cref="InviteCodeException">Not a code, the wrong code, or a damaged file.</exception>
    /// <exception cref="HttpRequestException">Offline.</exception>
    public async Task UseInviteCodeAsync(string code)
    {
        if (InviteCodes.Normalize(code) is null)
        {
            throw new InviteCodeException("Not an invite code.") { IsWrongCode = true };
        }

        var file = await _http.GetStringAsync(InviteFileUrl).ConfigureAwait(false);

        // The key derivation is slow on purpose: off the UI thread.
        var payload = await Task.Run(() => InviteCodes.Decrypt(file, code)).ConfigureAwait(false);
        var json = DeviceInfo.Platform == DevicePlatform.Android ? payload.Android : payload.Desktop;
        if (json is null)
        {
            throw new InviteCodeException("The invite has no client for this device.");
        }

        await ApplyAsync(json, GoogleClientSource.Invite).ConfigureAwait(false);
    }

    /// <summary>Uses the user's own Desktop client file (Windows).</summary>
    /// <exception cref="FormatException">Not a Desktop client file.</exception>
    public async Task UseOwnClientFileAsync(Stream file)
    {
        using var reader = new StreamReader(file, Encoding.UTF8);
        var json = await reader.ReadToEndAsync().ConfigureAwait(false);
        await ApplyAsync(json, GoogleClientSource.OwnProject).ConfigureAwait(false);
    }

    /// <summary>Uses the user's own Android client, given by its client id (Google gives no file for it).</summary>
    /// <exception cref="FormatException">Not a client id.</exception>
    public Task UseOwnAndroidClientIdAsync(string clientId)
    {
        var id = clientId.Trim();
        if (!id.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal) || id.Contains(' ', StringComparison.Ordinal))
        {
            throw new FormatException("A client id ends with .apps.googleusercontent.com.");
        }

        using var output = new MemoryStream();
        using (var json = new Utf8JsonWriter(output))
        {
            json.WriteStartObject();
            json.WriteStartObject("android");
            json.WriteString("client_id", id);
            json.WriteEndObject();
            json.WriteEndObject();
        }

        return ApplyAsync(Encoding.UTF8.GetString(output.ToArray()), GoogleClientSource.OwnProject);
    }

    /// <summary>Forgets the project set up on this device (back to the built-in one, if any).</summary>
    public async Task RemoveAsync()
    {
        TryDelete();
        var builtIn = GoogleClientSecretsLoader.Load();
        await _auth.UseClientAsync(builtIn is null ? null : _clients.Create(builtIn)).ConfigureAwait(false);
        Source = builtIn is null ? GoogleClientSource.None : GoogleClientSource.BuiltIn;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task ApplyAsync(string clientJson, GoogleClientSource source)
    {
        // Checked before anything is saved: a wrong file changes nothing.
        GoogleClientSecrets secrets;
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(clientJson)))
        {
            secrets = GoogleClientSecrets.Parse(stream);
        }

        var needsAndroidClient = DeviceInfo.Platform == DevicePlatform.Android;
        if (needsAndroidClient != (secrets.ClientSecret is null))
        {
            throw new FormatException(needsAndroidClient
                ? "This is a Desktop client; Android needs an Android client."
                : "This is an Android client; Windows needs a Desktop client.");
        }

        Save(new StoredClient(source == GoogleClientSource.Invite ? "invite" : "own", clientJson));
        await _auth.UseClientAsync(_clients.Create(secrets)).ConfigureAwait(false);
        Source = source;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static (GoogleClientSecrets?, GoogleClientSource) LoadInitial()
    {
        if (Load() is { } stored)
        {
            try
            {
                using var stream = new MemoryStream(Encoding.UTF8.GetBytes(stored.Client));
                return (GoogleClientSecrets.Parse(stream), stored.Kind == "invite" ? GoogleClientSource.Invite : GoogleClientSource.OwnProject);
            }
            catch (Exception ex) when (ex is FormatException or JsonException)
            {
                Debug.WriteLine($"[GoogleClientSetup] The saved client is invalid: {ex.Message}");
            }
        }

        var builtIn = GoogleClientSecretsLoader.Load();
        return (builtIn, builtIn is null ? GoogleClientSource.None : GoogleClientSource.BuiltIn);
    }

    private sealed record StoredClient(string Kind, string Client);

    private static StoredClient? Load()
    {
        try
        {
            if (!File.Exists(s_path))
            {
                return null;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(s_path));
            var root = document.RootElement;
            var kind = root.GetProperty("kind").GetString();
            var client = root.GetProperty("client").GetString();
            return kind is null || client is null ? null : new StoredClient(kind, client);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    private static void Save(StoredClient client)
    {
        using var output = new MemoryStream();
        using (var json = new Utf8JsonWriter(output))
        {
            json.WriteStartObject();
            json.WriteString("kind", client.Kind);
            json.WriteString("client", client.Client);
            json.WriteEndObject();
        }

        var temporary = s_path + ".tmp";
        File.WriteAllBytes(temporary, output.ToArray());
        File.Move(temporary, s_path, overwrite: true);
    }

    private static void TryDelete()
    {
        try
        {
            File.Delete(s_path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
