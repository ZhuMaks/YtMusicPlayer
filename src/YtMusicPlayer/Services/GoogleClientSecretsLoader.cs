using System.Diagnostics;
using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.Services;

/// <summary>
/// Loads the Google OAuth client from google-client.local.json, embedded into the app at build
/// time when the file exists (see YtMusicPlayer.csproj). The file is git-ignored.
/// </summary>
internal static class GoogleClientSecretsLoader
{
    private const string ResourceName = "google-client.local.json";

    /// <summary>Returns the client, or null when the file is missing or invalid.</summary>
    public static GoogleClientSecrets? Load()
    {
        using var stream = typeof(GoogleClientSecretsLoader).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            return null;
        }

        try
        {
            return GoogleClientSecrets.Parse(stream);
        }
        catch (Exception ex) when (ex is FormatException or System.Text.Json.JsonException)
        {
            Debug.WriteLine($"{ResourceName} is invalid: {ex.Message}");
            return null;
        }
    }
}
