using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube.Tests.Fakes;

/// <summary>Always signed in with a fixed access token.</summary>
internal sealed class FakeAuthService : IAuthService
{
    public const string Token = "test-access-token";

    public event EventHandler? SignInStateChanged
    {
        add { }
        remove { }
    }

    public bool IsConfigured => true;

    public UserProfile? CurrentUser { get; } = new("1", "Test");

    public bool IsSignedIn => true;

    public Task<bool> TryRestoreSessionAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);

    public Task<UserProfile> SignInAsync(CancellationToken cancellationToken = default) => Task.FromResult(CurrentUser!);

    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult(Token);
}
