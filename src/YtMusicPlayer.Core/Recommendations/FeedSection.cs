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

    /// <summary>"Mixes from songs": songs from radios of favourite tracks, mostly new ones.</summary>
    SongsForYou,

    /// <summary>One favourite artist's tracks (the playlist title is the artist's name).</summary>
    ArtistSpotlight,

    /// <summary>Covers and remixes of favourite tracks.</summary>
    CoversAndRemixes,

    /// <summary>Long music videos (mixes, compilations, hour-long versions) of favourite artists.</summary>
    LongVideos,

    /// <summary>One song each from artists the user has never played, found next to their favourites.</summary>
    NewArtists,
}

/// <summary>One shelf of the home feed.</summary>
public sealed record FeedSection(FeedSectionKind Kind, IReadOnlyList<Playlist> Playlists);

/// <summary>A built home feed and when it was built (kept on disk, so the page opens instantly).</summary>
/// <param name="CommunityPlaylists">Playlists of other people (null in files of older versions).</param>
public sealed record HomeFeedSnapshot(
    DateTimeOffset BuiltAt,
    IReadOnlyList<FeedSection> Sections,
    IReadOnlyList<PlaylistInfo>? CommunityPlaylists = null);
