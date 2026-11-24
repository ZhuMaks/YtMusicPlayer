namespace YtMusicPlayer.ViewModels;

/// <summary>A colourful genre tile on the home page ("Trending by genre").</summary>
/// <param name="Name">Name shown on the tile.</param>
/// <param name="Query">Search term for the chart (English works best on YouTube).</param>
/// <param name="StartColor">Gradient start colour.</param>
/// <param name="EndColor">Gradient end colour.</param>
public sealed record GenreTile(string Name, string Query, Color StartColor, Color EndColor)
{
    /// <summary>Diagonal gradient used as the tile background.</summary>
    public Brush Background { get; } = new LinearGradientBrush(
        [new GradientStop(StartColor, 0), new GradientStop(EndColor, 1)],
        new Point(0, 0),
        new Point(1, 1));

    /// <summary>The genres offered on the home page.</summary>
    /// <remarks>
    /// An explicit array (not a collection expression typed as IReadOnlyList): the Windows
    /// interop generator needs a concrete type to stay trimming/AOT-safe (warning CsWinRT1032).
    /// </remarks>
    public static IReadOnlyList<GenreTile> All { get; } = new GenreTile[]
    {
        new("Поп", "pop", Color.FromArgb("#E13300"), Color.FromArgb("#8D1E00")),
        new("Українська", "ukrainian", Color.FromArgb("#0057B7"), Color.FromArgb("#B89400")),
        new("Хіп-хоп", "hip hop", Color.FromArgb("#BA5D07"), Color.FromArgb("#5E2F04")),
        new("Рок", "rock", Color.FromArgb("#B02897"), Color.FromArgb("#561349")),
        new("Електроніка", "electronic", Color.FromArgb("#0D73EC"), Color.FromArgb("#063A77")),
        new("Метал", "metal", Color.FromArgb("#4A4A4A"), Color.FromArgb("#151515")),
        new("Фонк", "phonk", Color.FromArgb("#7358FF"), Color.FromArgb("#35278A")),
        new("Lo-fi", "lofi", Color.FromArgb("#477D95"), Color.FromArgb("#213C48")),
        new("K-pop", "kpop", Color.FromArgb("#E8115B"), Color.FromArgb("#7A0930")),
        new("Аніме", "anime songs", Color.FromArgb("#1E3264"), Color.FromArgb("#0B1430")),
        new("Інді", "indie", Color.FromArgb("#608108"), Color.FromArgb("#2F4004")),
        new("Джаз", "jazz", Color.FromArgb("#8C1932"), Color.FromArgb("#440C18")),
    };
}
