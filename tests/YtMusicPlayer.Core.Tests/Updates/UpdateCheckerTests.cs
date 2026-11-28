using YtMusicPlayer.Core.Updates;

namespace YtMusicPlayer.Core.Tests.Updates;

public sealed class UpdateCheckerTests
{
    private static readonly Uri s_page = new("https://github.com/x/y/releases/tag/v1.2.0");

    [Theory]
    [InlineData("v1.2.0", "1.2.0")]
    [InlineData("1.2", "1.2.0")]
    [InlineData("V2", "2.0.0")]
    [InlineData("v1.3.0-beta", "1.3.0")]
    public void ParseTag_ReadsTheVersion(string tag, string expected) =>
        Assert.Equal(Version.Parse(expected), UpdateChecker.ParseTag(tag));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    public void ParseTag_IgnoresTagsThatAreNoVersion(string? tag) =>
        Assert.Null(UpdateChecker.ParseTag(tag));

    [Theory]
    [InlineData("0.1.0", "0.2.0", true)]
    [InlineData("0.1.0", "0.1.0", false)]
    [InlineData("0.1", "0.1.0", false)] // 0.1 and 0.1.0 are the same version
    [InlineData("1.0.0", "0.9.9", false)]
    public async Task FindNewer_OffersOnlyANewerRelease(string current, string published, bool offered)
    {
        var checker = new UpdateChecker(new FixedSource(new AppRelease(Version.Parse(published), s_page, [])), Version.Parse(current));

        var release = await checker.FindNewerAsync();

        Assert.Equal(offered, release is not null);
    }

    [Fact]
    public async Task FindNewer_NothingPublished_IsNothingNew() =>
        Assert.Null(await new UpdateChecker(new FixedSource(null), new Version(0, 1, 0)).FindNewerAsync());

    [Fact]
    public void AssetFor_PicksThePlatformsFile()
    {
        var release = new AppRelease(new Version(1, 0, 0), s_page,
        [
            new("Source.zip", new Uri("https://x/src.zip")),
            new("YtMusicPlayer-1.0.0.apk", new Uri("https://x/app.apk")),
            new("YtMusicPlayer-1.0.0-win-x64.zip", new Uri("https://x/win.zip")),
        ]);

        Assert.Equal("YtMusicPlayer-1.0.0.apk", UpdateChecker.AssetFor(release, UpdatePlatform.Android)?.Name);
        Assert.Equal("YtMusicPlayer-1.0.0-win-x64.zip", UpdateChecker.AssetFor(release, UpdatePlatform.Windows)?.Name);
    }

    [Fact]
    public void AssetFor_AnInstallerWinsOverAZip()
    {
        var release = new AppRelease(new Version(1, 0, 0), s_page,
        [
            new("YtMusicPlayer-win.zip", new Uri("https://x/win.zip")),
            new("YtMusicPlayer-Setup.exe", new Uri("https://x/setup.exe")),
        ]);

        Assert.Equal("YtMusicPlayer-Setup.exe", UpdateChecker.AssetFor(release, UpdatePlatform.Windows)?.Name);
        Assert.Null(UpdateChecker.AssetFor(release, UpdatePlatform.Android));
    }

    private sealed class FixedSource(AppRelease? release) : IReleaseSource
    {
        public Task<AppRelease?> GetLatestAsync(CancellationToken cancellationToken = default) => Task.FromResult(release);
    }
}
