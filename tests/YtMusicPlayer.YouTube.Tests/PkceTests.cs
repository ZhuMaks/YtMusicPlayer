using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.YouTube.Tests;

public class PkceTests
{
    [Fact]
    public void CreateChallenge_MatchesRfc7636Example()
    {
        // Test vector from RFC 7636, Appendix B.
        var challenge = Pkce.CreateChallenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk");

        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", challenge);
    }

    [Fact]
    public void CreateVerifier_Is43UrlSafeCharacters()
    {
        var verifier = Pkce.CreateVerifier();

        Assert.Equal(43, verifier.Length);
        Assert.All(verifier, c => Assert.True(char.IsAsciiLetterOrDigit(c) || c is '-' or '_'));
    }

    [Fact]
    public void CreateState_IsDifferentEveryTime()
    {
        Assert.NotEqual(Pkce.CreateState(), Pkce.CreateState());
    }
}
