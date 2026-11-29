using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.YouTube.Tests;

public sealed class InviteCodesTests
{
    private const string DesktopJson = """{"installed":{"client_id":"d.apps.googleusercontent.com","client_secret":"x"}}""";
    private const string AndroidJson = """{"android":{"client_id":"a.apps.googleusercontent.com"}}""";

    // Written by another implementation of the format (Python), with the code
    // YTMP-0000-1111-2222-3333-ABCD: the app must open files the tool writes.
    private const string ForeignFile = """
        {
          "format": 1,
          "iterations": 10000,
          "salt": "lxA+nchEGuMyzsLnuUDkgw==",
          "iv": "XJJBk3INfJDT5ax+ICre/Q==",
          "data": "5y6rysWxaBiA3pSXDFv8/zo0orqN+wpO+mtQh0kwqAHW8RE7qk6LiTu+N9twjBt0DQNhY3Nbau1UEF5Ls37XBc2A4uyW2TDjEdfJFdKlzV4mo5OilxT0YO7C96fpNNr4llYVXu2v3yVgQr+0YKOwkUeadRp/8KJViypnGzPfrV5dZ8FP2RpogiQAgAqFO2bvGss4kCqq5rt/afcZin8zIZFdtuhTde8HeiwNegZgE7IWd+jR3DMnqKbX2w+2tWY3",
          "mac": "uf8glvWcJZXj7ox1tuMFo8hxhhZp5XCt4JM3D4Fq6r4="
        }
        """;

    [Fact]
    public void NewCode_LooksLikeACode_AndIsDifferentEveryTime()
    {
        var a = InviteCodes.NewCode();
        var b = InviteCodes.NewCode();

        Assert.Matches("^YTMP(-[0-9A-HJKMNP-TV-Z]{4}){5}$", a);
        Assert.NotEqual(a, b);
        Assert.NotNull(InviteCodes.Normalize(a));
    }

    [Theory]
    [InlineData("YTMP-0000-1111-2222-3333-ABCD")]
    [InlineData("ytmp 0000 1111 2222 3333 abcd")]
    [InlineData("  0000-1111-2222-3333-ABCD ")]
    [InlineData("YTMP-OOOO-IIII-2222-3333-ABCD")] // O and I typed for 0 and 1
    [InlineData("YTMP-0000-LLLL-2222-3333-ABCD")]
    public void Normalize_IsForgiving(string typed) =>
        Assert.Equal("0000111122223333ABCD", InviteCodes.Normalize(typed));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("YTMP-0000")]
    [InlineData("YTMP-0000-1111-2222-3333-ABCU")] // U is not in the alphabet
    [InlineData("hello world, this is no code")]
    public void Normalize_RefusesWhatIsNoCode(string? typed) => Assert.Null(InviteCodes.Normalize(typed));

    [Fact]
    public void EncryptThenDecrypt_GivesTheClientsBack()
    {
        var code = InviteCodes.NewCode();
        var file = InviteCodes.Encrypt(new InvitePayload(DesktopJson, AndroidJson), code, iterations: 10_000);

        var payload = InviteCodes.Decrypt(file, code.ToLowerInvariant());

        Assert.Equal(DesktopJson, payload.Desktop);
        Assert.Equal(AndroidJson, payload.Android);
        Assert.DoesNotContain("client_id", file, StringComparison.Ordinal); // nothing readable in the file
    }

    [Fact]
    public void Decrypt_OpensAFileWrittenByTheTool() =>
        Assert.Equal(AndroidJson, InviteCodes.Decrypt(ForeignFile, "YTMP-0000-1111-2222-3333-ABCD").Android);

    [Fact]
    public void Decrypt_WithTheWrongCode_Fails()
    {
        var file = InviteCodes.Encrypt(new InvitePayload(DesktopJson, null), InviteCodes.NewCode(), iterations: 10_000);

        var error = Assert.Throws<InviteCodeException>(() => InviteCodes.Decrypt(file, InviteCodes.NewCode()));

        Assert.True(error.IsWrongCode);
    }

    [Fact]
    public void Decrypt_DetectsAChangedFile()
    {
        var tampered = ForeignFile.Replace("\"data\": \"5y6r", "\"data\": \"6y6r", StringComparison.Ordinal);

        Assert.Throws<InviteCodeException>(() => InviteCodes.Decrypt(tampered, "YTMP-0000-1111-2222-3333-ABCD"));
        Assert.Throws<InviteCodeException>(() => InviteCodes.Decrypt("not json", "YTMP-0000-1111-2222-3333-ABCD"));
    }

    [Fact]
    public void Payload_DoesNotPrintTheClients() =>
        Assert.DoesNotContain("client", new InvitePayload(DesktopJson, AndroidJson).ToString(), StringComparison.Ordinal);
}
