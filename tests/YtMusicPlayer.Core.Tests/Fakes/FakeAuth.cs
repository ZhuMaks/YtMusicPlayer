using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Tests.Fakes;

/// <summary>Sign-in state controlled by the test.</summary>
internal sealed class FakeAuth : IAuthService
{
    public event EventHandler? SignInStateChanged;

    public bool IsConfigured { get; set; } = true;

    public bool IsSignedIn { get; set; } = true;

    /// <summary>Whether <see cref="TryRestoreSessionAsync"/> finds a saved session.</summary>
    public bool HasSavedSession { get; set; }

    public UserProfile? CurrentUser => IsSignedIn ? new UserProfile("1", "Test") : null;

    public Task<bool> TryRestoreSessionAsync(CancellationToken cancellationToken = default)
    {
        IsSignedIn |= HasSavedSession;
        return Task.FromResult(IsSignedIn);
    }

    public Task<UserProfile> SignInAsync(CancellationToken cancellationToken = default)
    {
        IsSignedIn = true;
        SignInStateChanged?.Invoke(this, EventArgs.Empty);
        return Task.FromResult(CurrentUser!);
    }

    public Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        IsSignedIn = false;
        SignInStateChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult("token");
}
