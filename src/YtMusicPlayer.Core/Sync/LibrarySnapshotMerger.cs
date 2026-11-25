using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Search;

namespace YtMusicPlayer.Core.Sync;

/// <summary>
/// Combines the library of this device with the one from the cloud.
/// </summary>
/// <remarks>
/// <para>Rules ("last writer wins" per item):</para>
/// <list type="bullet">
/// <item>A like and a deletion of the same like: the later one wins (a tie counts as deleted).</item>
/// <item>Two versions of a playlist: the one changed later wins as a whole (name and tracks).
/// A deletion wins over versions older than it.</item>
/// <item>History plays are only ever added, so both histories are simply joined.</item>
/// <item>Search queries: like likes (the later of "searched" and "removed" wins), the newest
/// <see cref="RecentSearches.MaxCount"/> are kept. Settings and each device's playback session:
/// the later change wins.</item>
/// </list>
/// <para>Except for track metadata (where the cloud copy wins), the result does not depend on which
/// side is "local": every device ends up with the same library, whatever the order of syncs.</para>
/// </remarks>
public static class LibrarySnapshotMerger
{
    public static LibrarySnapshot Merge(LibrarySnapshot local, LibrarySnapshot remote)
    {
        ArgumentNullException.ThrowIfNull(local);
        ArgumentNullException.ThrowIfNull(remote);

        // The newest deletion per item.
        var tombstones = local.Tombstones
            .Concat(remote.Tombstones)
            .GroupBy(t => (t.Kind, t.Id))
            .ToDictionary(g => g.Key, g => g.MaxBy(t => t.DeletedAtUtc)!);

        var likes = new List<SyncedLike>();
        foreach (var group in local.Likes.Concat(remote.Likes).GroupBy(l => l.TrackId, StringComparer.Ordinal))
        {
            var like = group.MaxBy(l => l.LikedAtUtc)!;
            if (IsDeletedAfter(tombstones, SyncItemKind.Like, like.TrackId, like.LikedAtUtc))
            {
                continue;
            }

            // Liked again after the deletion: the deletion no longer matters.
            tombstones.Remove((SyncItemKind.Like, like.TrackId));
            likes.Add(like);
        }

        var playlists = new List<SyncedPlaylist>();
        foreach (var group in local.Playlists.Concat(remote.Playlists).GroupBy(p => p.Id, StringComparer.Ordinal))
        {
            var playlist = group.Aggregate(PickNewer);
            if (IsDeletedAfter(tombstones, SyncItemKind.Playlist, playlist.Id, playlist.UpdatedAtUtc))
            {
                continue;
            }

            tombstones.Remove((SyncItemKind.Playlist, playlist.Id));
            playlists.Add(playlist);
        }

        var searches = new List<SyncedSearch>();
        foreach (var group in local.SearchHistory.Concat(remote.SearchHistory).GroupBy(s => RecentSearches.Key(s.Query), StringComparer.Ordinal))
        {
            var search = group.Aggregate(PickNewer);
            if (IsDeletedAfter(tombstones, SyncItemKind.SearchQuery, group.Key, search.SearchedAtUtc))
            {
                continue;
            }

            tombstones.Remove((SyncItemKind.SearchQuery, group.Key));
            searches.Add(search);
        }

        var settings = local.Settings
            .Concat(remote.Settings)
            .GroupBy(s => s.Key, StringComparer.Ordinal)
            .Select(g => g.Aggregate(PickNewer))
            .OrderBy(s => s.Key, StringComparer.Ordinal)
            .ToList();

        var sessions = local.Sessions
            .Concat(remote.Sessions)
            .GroupBy(s => s.DeviceId, StringComparer.Ordinal)
            .Select(g => g.Aggregate(PickNewer))
            .OrderBy(s => s.DeviceId, StringComparer.Ordinal)
            .ToList();

        var history = local.History
            .Concat(remote.History)
            .DistinctBy(p => (p.TrackId, p.PlayedAtUtc))
            .OrderByDescending(p => p.PlayedAtUtc)
            .ThenBy(p => p.TrackId, StringComparer.Ordinal)
            .ToList();

        return new LibrarySnapshot
        {
            Tracks = MergeTracks(local.Tracks, remote.Tracks, likes, playlists, history, sessions),
            Likes = likes.OrderBy(l => l.TrackId, StringComparer.Ordinal).ToList(),
            Playlists = playlists.OrderBy(p => p.Id, StringComparer.Ordinal).ToList(),
            History = history,
            Tombstones = tombstones.Values
                .OrderBy(t => t.Kind)
                .ThenBy(t => t.Id, StringComparer.Ordinal)
                .ToList(),
            SearchHistory = searches
                .OrderByDescending(s => s.SearchedAtUtc)
                .ThenBy(s => s.Query, StringComparer.Ordinal)
                .Take(RecentSearches.MaxCount)
                .ToList(),
            Settings = settings,
            Sessions = sessions,
        };
    }

    private static bool IsDeletedAfter(Dictionary<(SyncItemKind, string), SyncTombstone> tombstones, SyncItemKind kind, string id, DateTime version) =>
        tombstones.TryGetValue((kind, id), out var deleted) && deleted.DeletedAtUtc >= version;

    private static SyncedPlaylist PickNewer(SyncedPlaylist a, SyncedPlaylist b)
    {
        var byTime = a.UpdatedAtUtc.CompareTo(b.UpdatedAtUtc);
        if (byTime != 0)
        {
            return byTime > 0 ? a : b;
        }

        // Same time, different content (practically never): any fixed rule works, as long as every
        // device picks the same version.
        return string.CompareOrdinal(Fingerprint(a), Fingerprint(b)) >= 0 ? a : b;
    }

    // Ties (practically never) are broken by the text, so every device picks the same version.
    private static SyncedSearch PickNewer(SyncedSearch a, SyncedSearch b)
    {
        var byTime = a.SearchedAtUtc.CompareTo(b.SearchedAtUtc);
        return byTime != 0 ? (byTime > 0 ? a : b) : (string.CompareOrdinal(a.Query, b.Query) >= 0 ? a : b);
    }

    private static SyncedSetting PickNewer(SyncedSetting a, SyncedSetting b)
    {
        var byTime = a.UpdatedAtUtc.CompareTo(b.UpdatedAtUtc);
        return byTime != 0 ? (byTime > 0 ? a : b) : (string.CompareOrdinal(a.Value, b.Value) >= 0 ? a : b);
    }

    private static SyncedSession PickNewer(SyncedSession a, SyncedSession b)
    {
        var byTime = a.UpdatedAtUtc.CompareTo(b.UpdatedAtUtc);
        return byTime != 0
            ? (byTime > 0 ? a : b)
            : (string.CompareOrdinal(string.Join(',', a.TrackIds), string.Join(',', b.TrackIds)) >= 0 ? a : b);
    }

    private static string Fingerprint(SyncedPlaylist playlist) =>
        playlist.Name + "\u001f" + string.Join('\u001f', playlist.TrackIds);

    // Only tracks something still refers to; the cloud copy wins, but never loses details the local copy has.
    private static List<Track> MergeTracks(
        IReadOnlyList<Track> local,
        IReadOnlyList<Track> remote,
        List<SyncedLike> likes,
        List<SyncedPlaylist> playlists,
        List<SyncedPlay> history,
        List<SyncedSession> sessions)
    {
        var used = likes.Select(l => l.TrackId)
            .Concat(playlists.SelectMany(p => p.TrackIds))
            .Concat(history.Select(p => p.TrackId))
            .Concat(sessions.SelectMany(s => s.TrackIds))
            .ToHashSet(StringComparer.Ordinal);

        var tracks = new Dictionary<string, Track>(StringComparer.Ordinal);
        foreach (var track in local)
        {
            tracks.TryAdd(track.Id, track);
        }

        foreach (var track in remote)
        {
            tracks[track.Id] = tracks.TryGetValue(track.Id, out var known)
                ? track with
                {
                    Duration = track.Duration == TimeSpan.Zero ? known.Duration : track.Duration,
                    ThumbnailUrl = track.ThumbnailUrl ?? known.ThumbnailUrl,
                    Album = track.Album ?? known.Album,
                }
                : track;
        }

        return tracks.Values
            .Where(t => used.Contains(t.Id))
            .OrderBy(t => t.Id, StringComparer.Ordinal)
            .ToList();
    }
}
