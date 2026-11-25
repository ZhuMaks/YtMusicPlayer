using System.Text;
using YtMusicPlayer.YouTube.Auth;

namespace YtMusicPlayer.YouTube.Tests;

public class GoogleClientSecretsTests
{
    [Fact]
    public void Parse_DesktopClientFile_ReadsIdAndSecret()
    {
        var secrets = GoogleClientSecrets.Parse(ToStream(
            """{"installed":{"client_id":"id.apps.googleusercontent.com","client_secret":"s3cret","redirect_uris":["http://localhost"]}}"""));

        Assert.Equal("id.apps.googleusercontent.com", secrets.ClientId);
        Assert.Equal("s3cret", secrets.ClientSecret);
    }

    [Fact]
    public void Parse_AndroidSection_ReadsIdWithoutSecret()
    {
        var secrets = GoogleClientSecrets.Parse(ToStream("""{"android":{"client_id":"android.apps.googleusercontent.com"}}"""));

        Assert.Equal("android.apps.googleusercontent.com", secrets.ClientId);
        Assert.Null(secrets.ClientSecret);
    }

    [Theory]
    [InlineData("""{"web":{"client_id":"a","client_secret":"b"}}""")]
    [InlineData("""{"android":{"client_id":""}}""")]
    [InlineData("""{"installed":{"client_id":"a"}}""")]
    [InlineData("""{"installed":{"client_id":"","client_secret":"b"}}""")]
    public void Parse_WrongFile_ThrowsFormatException(string json)
    {
        Assert.Throws<FormatException>(() => GoogleClientSecrets.Parse(ToStream(json)));
    }

    [Fact]
    public void ToString_DoesNotRevealSecret()
    {
        var text = new GoogleClientSecrets("id", "s3cret").ToString();

        Assert.DoesNotContain("s3cret", text, StringComparison.Ordinal);
    }

    private static MemoryStream ToStream(string json) => new(Encoding.UTF8.GetBytes(json));
}
