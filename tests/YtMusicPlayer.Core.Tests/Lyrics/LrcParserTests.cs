using YtMusicPlayer.Core.Lyrics;

namespace YtMusicPlayer.Core.Tests.Lyrics;

public sealed class LrcParserTests
{
    [Fact]
    public void Parse_ReadsTimesAndText()
    {
        var lines = LrcParser.Parse("[00:12.50] First line\n[01:02.3]Second line");

        Assert.Equal(
            [(TimeSpan.FromSeconds(12.5), "First line"), (TimeSpan.FromSeconds(62.3), "Second line")],
            lines.Select(l => (l.Time, l.Text)));
    }

    [Fact]
    public void Parse_LineWithSeveralTags_RepeatsInTimeOrder()
    {
        // A chorus written once for two times.
        var lines = LrcParser.Parse("[00:30.00][00:10.00]Chorus\n[00:20.00]Verse");

        Assert.Equal(["Chorus", "Verse", "Chorus"], lines.Select(l => l.Text));
        Assert.Equal(TimeSpan.FromSeconds(10), lines[0].Time);
    }

    [Fact]
    public void Parse_EmptyLine_BecomesNote_AndTagsWithoutTimeAreSkipped()
    {
        var lines = LrcParser.Parse("[ar:Artist]\n[ti:Title]\n[00:05.00]\n[00:07.00]Words");

        Assert.Equal(["♪", "Words"], lines.Select(l => l.Text));
    }

    [Fact]
    public void Parse_Empty_ReturnsNothing() => Assert.Empty(LrcParser.Parse(string.Empty));
}

public sealed class TrackLyricsTests
{
    private static readonly TrackLyrics s_synced = new(
        [
            new(TimeSpan.FromSeconds(10), "one"),
            new(TimeSpan.FromSeconds(20), "two"),
            new(TimeSpan.FromSeconds(30), "three"),
        ],
        IsSynced: true);

    [Theory]
    [InlineData(0, -1)]
    [InlineData(9.9, -1)]
    [InlineData(10, 0)]
    [InlineData(19.99, 0)]
    [InlineData(20, 1)]
    [InlineData(500, 2)]
    public void LineAt_FindsTheLineBeingSung(double seconds, int expected) =>
        Assert.Equal(expected, s_synced.LineAt(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void LineAt_Unsynced_IsAlwaysMinusOne()
    {
        var plain = s_synced with { IsSynced = false };

        Assert.Equal(-1, plain.LineAt(TimeSpan.FromSeconds(25)));
    }
}
