using System.Globalization;

namespace YtMusicPlayer.Localization;

/// <summary>
/// Picks the word form for a number: Ukrainian has three ("1 раз", "2 рази", "5 разів"),
/// English two ("1 time", "2 times"). Each text has a One, Few and Many resource.
/// </summary>
public static class Plural
{
    public static string Format(long count, string one, string few, string many) =>
        Loc.Format(Pick(count, one, few, many), count.ToString("N0", CultureInfo.CurrentCulture));

    private static string Pick(long count, string one, string few, string many)
    {
        if (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "uk")
        {
            return count == 1 ? one : many;
        }

        var lastDigit = count % 10;
        var lastTwo = count % 100;
        return lastDigit == 1 && lastTwo != 11 ? one
            : lastDigit is >= 2 and <= 4 && lastTwo is < 12 or > 14 ? few
            : many;
    }
}
