using System.Net;
using Microsoft.Extensions.Time.Testing;
using YtMusicPlayer.YouTube.Auth;
using YtMusicPlayer.YouTube.Tests.Fakes;

namespace YtMusicPlayer.YouTube.Tests;

public sealed class GoogleAuthServiceTests : IDisposable
{
    private const string UserInfoJson = """{"sub":"42","name":"Max","email":"max@example.com"}""";

    // FakeTimeProvider = a clock the test controls, so token expiry can be tested without waiting.
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeTokenStore _store = new();
    private FakeHttpHandler? _handler;
    private HttpClient? _http;
    private GoogleAuthService? _service;

    public void Dispose()
    {
        _service?.Dispose();
        _http?.Dispose();
        _handler?.Dispose();
    }

    [Fact]
    public async Task TryRestoreSession_WithValidToken_SignsInWithoutRefresh()
    {
        _store.Saved = new OAuthTokens("access", "refresh", _time.GetUtcNow().AddMinutes(30));
        var service = CreateService((request, _) => (HttpStatusCode.OK, UserInfoJson));

        Assert.True(await service.TryRestoreSessionAsync());
        Assert.Equal("Max", service.CurrentUser?.Name);
        Assert.DoesNotContain(_handler!.Requests, r => r.Request.RequestUri!.Host == "oauth2.googleapis.com");
    }

    [Fact]
    public async Task GetAccessToken_WhenExpired_RefreshesAndSavesNewToken()
    {
        _store.Saved = new OAuthTokens("old", "refresh", _time.GetUtcNow().AddMinutes(30));
        var service = CreateService((request, body) => request.RequestUri!.AbsolutePath == "/token"
            ? (HttpStatusCode.OK, """{"access_token":"new","expires_in":3600}""")
            : (HttpStatusCode.OK, UserInfoJson));
        await service.TryRestoreSessionAsync();

        _time.Advance(TimeSpan.FromHours(1));
        var token = await service.GetAccessTokenAsync();

        Assert.Equal("new", token);
        Assert.Equal("new", _store.Saved?.AccessToken);
        Assert.Equal("refresh", _store.Saved?.RefreshToken);
        Assert.Contains(_handler!.Requests, r => r.Body.Contains("grant_type=refresh_token", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetAccessToken_WhenRefreshIsRejected_SignsOutAndClearsStore()
    {
        _store.Saved = new OAuthTokens("old", "revoked", _time.GetUtcNow().AddMinutes(30));
        var service = CreateService((request, _) => request.RequestUri!.AbsolutePath == "/token"
            ? (HttpStatusCode.BadRequest, """{"error":"invalid_grant","error_description":"Token has been expired or revoked."}""")
            : (HttpStatusCode.OK, UserInfoJson));
        await service.TryRestoreSessionAsync();
        var signInChanges = 0;
        service.SignInStateChanged += (_, _) => signInChanges++;

        _time.Advance(TimeSpan.FromHours(1));
        var ex = await Assert.ThrowsAsync<GoogleAuthException>(() => service.GetAccessTokenAsync());

        Assert.True(ex.IsInvalidGrant);
        Assert.False(service.IsSignedIn);
        Assert.Null(_store.Saved);
        Assert.Equal(1, signInChanges);
    }

    [Fact]
    public async Task TryRestoreSession_WithoutSavedTokens_ReturnsFalse()
    {
        var service = CreateService((_, _) => (HttpStatusCode.OK, UserInfoJson));

        Assert.False(await service.TryRestoreSessionAsync());
        Assert.Empty(_handler!.Requests);
    }

    [Fact]
    public async Task NotConfigured_CannotSignIn()
    {
        using var service = new GoogleAuthService(null, _store, new FakeBrowser(), _time);

        Assert.False(service.IsConfigured);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SignInAsync());
    }

    private GoogleAuthService CreateService(Func<HttpRequestMessage, string, (HttpStatusCode, string)> respond)
    {
        _handler = new FakeHttpHandler(respond);
        _http = new HttpClient(_handler, disposeHandler: false);
        var client = new GoogleOAuthClient(_http, new GoogleClientSecrets("id", "secret"), _time);
        _service = new GoogleAuthService(client, _store, new FakeBrowser(), _time);
        return _service;
    }
}
