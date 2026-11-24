using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.Core.Recommendations;

/// <summary>Kind of a home feed shelf; the UI chooses the localized heading.</summary>
public enum FeedSectionKind
{
    /// <summary>Daily Mixes and Discover Mix.</summary>
    Mixes,

    /// <summary>Single tracks the user has never played, similar to their taste.</summary>
    NewForYou,

    /// <summary>"Because you listened to ...": radios from the latest played tracks.</summary>
    BecauseYouListened,

    /// <summary>Radio stations built around the user's favourite artists.</summary>
    ArtistRadios,
}

/// <summary>One shelf of the home feed.</summary>
public sealed record FeedSection(FeedSectionKind Kind, IReadOnlyList<Playlist> Playlists);
