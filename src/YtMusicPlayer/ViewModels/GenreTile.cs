using YtMusicPlayer.Localization;
using YtMusicPlayer.Resources.Strings;

namespace YtMusicPlayer.ViewModels;

/// <summary>A mood or genre chip on the home page; a click opens matching popular tracks.</summary>
/// <param name="NameKey">Resource key of the name shown on the chip.</param>
/// <param name="Query">Search term for the chart (English works best on YouTube).</param>
/// <param name="IsMood">A mood ("Relax") rather than a genre: the list is titled just by its name.</param>
public sealed record GenreTile(string NameKey, string Query, bool IsMood = false)
{
    /// <summary>Name in the current UI language.</summary>
    public string Name => TrExtension.Get(NameKey);

    /// <summary>The moods (first, as in YouTube Music) and genres offered on the home page.</summary>
    /// <remarks>
    /// An explicit array (not a collection expression typed as IReadOnlyList): the Windows
    /// interop generator needs a concrete type to stay trimming/AOT-safe (warning CsWinRT1032).
    /// </remarks>
    public static IReadOnlyList<GenreTile> All { get; } = new GenreTile[]
    {
        new(nameof(AppResources.Mood_Relax), "chill relaxing songs", IsMood: true),
        new(nameof(AppResources.Mood_Energy), "energetic upbeat songs", IsMood: true),
        new(nameof(AppResources.Mood_Focus), "focus study music", IsMood: true),
        new(nameof(AppResources.Mood_Sad), "sad songs", IsMood: true),
        new(nameof(AppResources.Mood_Party), "party hits", IsMood: true),
        new(nameof(AppResources.Mood_Workout), "workout music", IsMood: true),
        new(nameof(AppResources.Mood_Sleep), "calm sleep music", IsMood: true),
        new(nameof(AppResources.Genre_Pop), "pop"),
        new(nameof(AppResources.Genre_Ukrainian), "ukrainian"),
        new(nameof(AppResources.Genre_HipHop), "hip hop"),
        new(nameof(AppResources.Genre_Rock), "rock"),
        new(nameof(AppResources.Genre_Electronic), "electronic"),
        new(nameof(AppResources.Genre_Metal), "metal"),
        new(nameof(AppResources.Genre_Phonk), "phonk"),
        new(nameof(AppResources.Genre_Lofi), "lofi"),
        new(nameof(AppResources.Genre_Kpop), "kpop"),
        new(nameof(AppResources.Genre_Anime), "anime songs"),
        new(nameof(AppResources.Genre_Indie), "indie"),
        new(nameof(AppResources.Genre_Jazz), "jazz"),
    };
}
