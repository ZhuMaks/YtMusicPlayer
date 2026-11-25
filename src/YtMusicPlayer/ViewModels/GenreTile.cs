namespace YtMusicPlayer.ViewModels;

/// <summary>A genre chip on the home page; a click opens that genre's trending tracks.</summary>
/// <param name="Name">Name shown on the chip.</param>
/// <param name="Query">Search term for the chart (English works best on YouTube).</param>
public sealed record GenreTile(string Name, string Query)
{
    /// <summary>The genres offered on the home page.</summary>
    /// <remarks>
    /// An explicit array (not a collection expression typed as IReadOnlyList): the Windows
    /// interop generator needs a concrete type to stay trimming/AOT-safe (warning CsWinRT1032).
    /// </remarks>
    public static IReadOnlyList<GenreTile> All { get; } = new GenreTile[]
    {
        new("Поп", "pop"),
        new("Українська", "ukrainian"),
        new("Хіп-хоп", "hip hop"),
        new("Рок", "rock"),
        new("Електроніка", "electronic"),
        new("Метал", "metal"),
        new("Фонк", "phonk"),
        new("Lo-fi", "lofi"),
        new("K-pop", "kpop"),
        new("Аніме", "anime songs"),
        new("Інді", "indie"),
        new("Джаз", "jazz"),
    };
}
