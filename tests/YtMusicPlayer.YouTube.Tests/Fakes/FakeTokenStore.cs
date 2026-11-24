using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.YouTube.Tests.Fakes;

internal sealed class FakeTokenStore : ITokenStore
{
    public OAuthTokens? Saved { get; set; }

    public Task<OAuthTokens?> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Saved);

    public Task SaveAsync(OAuthTokens tokens, CancellationToken cancellationToken = default)
    {
        Saved = tokens;
        return Task.CompletedTask;
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        Saved = null;
        return Task.CompletedTask;
    }
}
