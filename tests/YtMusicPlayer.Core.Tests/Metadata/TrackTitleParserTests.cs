using YtMusicPlayer.Core.Metadata;

namespace YtMusicPlayer.Core.Tests.Metadata;

public class TrackTitleParserTests
{
    [Theory]
    [InlineData("Imagine Dragons - Believer (Official Music Video)", "ImagineDragonsVEVO", "Imagine Dragons", "Believer")]
    [InlineData("Believer", "Imagine Dragons - Topic", "Imagine Dragons", "Believer")]
    [InlineData("Океан Ельзи – Обійми [Official Video]", "Okean Elzy", "Океан Ельзи", "Обійми")]
    [InlineData("Some Song (Lyrics)", "CoolMusicChannel", "CoolMusicChannel", "Some Song")]
    [InlineData("Daft Punk — Get Lucky (Audio)", "DaftPunk", "Daft Punk", "Get Lucky")]
    public void Parse_ExtractsArtistAndCleanTitle(string videoTitle, string channel, string artist, string title)
    {
        var result = TrackTitleParser.Parse(videoTitle, channel);

        Assert.Equal(artist, result.Artist);
        Assert.Equal(title, result.Title);
    }

    [Fact]
    public void Parse_KeepsHyphenInsideWords()
    {
        var result = TrackTitleParser.Parse("Lo-fi beats to study", "Lofi Girl");

        Assert.Equal("Lofi Girl", result.Artist);
        Assert.Equal("Lo-fi beats to study", result.Title);
    }
}
