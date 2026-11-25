using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Localization;
using YtMusicPlayer.Resources.Strings;

namespace YtMusicPlayer.ViewModels;

/// <summary>Display data for a mix/radio card on the home page.</summary>
/// <param name="Playlist">The generated playlist behind the card.</param>
/// <param name="Subtitle">"Artist A, Artist B and others".</param>
public sealed record MixCard(Playlist Playlist, string Subtitle)
{
    /// <summary>Title in the UI language (Core names some mixes in English).</summary>
    public string Title => Playlist.Id switch
    {
        "mix:top" => AppResources.Mix_Top,
        "mix:forgotten" => AppResources.Mix_Forgotten,
        "mix:onrepeat" => AppResources.Mix_OnRepeat,
        "mix:liked" => AppResources.Mix_Liked,
        "mix:daypart:Morning" => AppResources.Mix_Morning,
        "mix:daypart:Afternoon" => AppResources.Mix_Afternoon,
        "mix:daypart:Evening" => AppResources.Mix_Evening,
        "mix:daypart:Night" => AppResources.Mix_Night,
        _ => Playlist.Title,
    };

    public string? CoverUrl => Playlist.ThumbnailUrl;

    /// <summary>Builds the card; the subtitle names the most frequent artists of the mix.</summary>
    public static MixCard From(Playlist playlist)
    {
        ArgumentNullException.ThrowIfNull(playlist);

        var artists = playlist.Tracks
            .GroupBy(t => t.Artist, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .ToList();

        var subtitle = artists.Count switch
        {
            0 => string.Empty,
            <= 2 => string.Join(", ", artists),
            _ => Loc.Format(AppResources.Mix_ArtistsAndOthersFormat, artists[0], artists[1]),
        };

        return new MixCard(playlist, subtitle);
    }
}
