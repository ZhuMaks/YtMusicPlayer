using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.Services;

/// <summary>
/// Keeps OAuth tokens in the OS secure storage: DPAPI-encrypted data on Windows,
/// Android Keystore on Android. Tokens never go to Preferences or plain files.
/// </summary>
public sealed class SecureStorageTokenStore : ITokenStore
{
    private const string Key = "google.oauth.tokens";

    public async Task<OAuthTokens?> LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var json = await SecureStorage.Default.GetAsync(Key);
            return json is null ? null : OAuthTokens.FromJson(json);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The key store can become unreadable (e.g. after reinstall on Android): start clean.
            SecureStorage.Default.Remove(Key);
            return null;
        }
    }

    public Task SaveAsync(OAuthTokens tokens, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        return SecureStorage.Default.SetAsync(Key, tokens.ToJson());
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        SecureStorage.Default.Remove(Key);
        return Task.CompletedTask;
    }
}
