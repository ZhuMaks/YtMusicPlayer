using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.ViewModels;

/// <summary>Display data for a mix/radio card on the home page.</summary>
/// <param name="Playlist">The generated playlist behind the card.</param>
/// <param name="Subtitle">"Artist A, Artist B та інші".</param>
public sealed record MixCard(Playlist Playlist, string Subtitle)
{
    /// <summary>Title in the UI language (Core names some mixes in English).</summary>
    public string Title => Playlist.Id switch
    {
        "mix:top" => "Ваш топ",
        "mix:forgotten" => "Давно не слухали",
        "mix:onrepeat" => "На повторі",
        "mix:liked" => "Улюблене та схоже",
        "mix:daypart:Morning" => "Ранковий мікс",
        "mix:daypart:Afternoon" => "Денний мікс",
        "mix:daypart:Evening" => "Вечірній мікс",
        "mix:daypart:Night" => "Нічний мікс",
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
            _ => $"{artists[0]}, {artists[1]} та інші",
        };

        return new MixCard(playlist, subtitle);
    }
}
