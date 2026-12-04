using Microsoft.EntityFrameworkCore;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Search;
using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.Data.Entities;

namespace YtMusicPlayer.Data;

/// <summary><see cref="ILibrarySyncRepository"/> over the local SQLite database.</summary>
/// <remarks>
/// Merging does not raise <see cref="LibraryChangeNotifier.Changed"/>: these changes came from the
/// cloud, and announcing them would only start another sync.
/// </remarks>
public sealed class SqliteLibrarySyncRepository(IDbContextFactory<LibraryDbContext> contextFactory) : ILibrarySyncRepository
{
    public async Task<LibrarySnapshot> ExportAsync(CancellationToken cancellationToken = default)
    {
        // The history goes into monthly files (ExportHistoryMonthAsync), not into the main file.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await ExportAsync(db, historyLimit: 0, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, int>> GetHistoryMonthCountsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // GROUP BY in SQLite (EF turns .Year/.Month into strftime): one small row per month.
        var rows = await db.History
            .GroupBy(h => new { h.PlayedAtUtc.Year, h.PlayedAtUtc.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => SyncFiles.MonthKey(r.Year, r.Month), r => r.Count, StringComparer.Ordinal);
    }

    public async Task<HistoryMonthSnapshot> ExportHistoryMonthAsync(string month, CancellationToken cancellationToken = default)
    {
        var start = SyncFiles.MonthStart(month);
        var end = start.AddMonths(1);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var plays = (await db.History
                .AsNoTracking()
                .Where(h => h.PlayedAtUtc >= start && h.PlayedAtUtc < end)
                .Select(h => new { h.TrackId, h.PlayedAtUtc })
                .ToListAsync(cancellationToken))
            .Select(h => new SyncedPlay(h.TrackId, Utc(h.PlayedAtUtc)))
            .Distinct()
            .OrderByDescending(p => p.PlayedAtUtc)
            .ThenBy(p => p.TrackId, StringComparer.Ordinal)
            .ToList();

        var ids = plays.Select(p => p.TrackId).Distinct(StringComparer.Ordinal).ToList();
        var tracks = await db.Tracks.AsNoTracking().Where(t => ids.Contains(t.Id)).ToListAsync(cancellationToken);

        return new HistoryMonthSnapshot
        {
            Month = month,
            Tracks = tracks.Select(t => t.ToModel()).OrderBy(t => t.Id, StringComparer.Ordinal).ToList(),
            Plays = plays,
        };
    }

    public async Task<int> MergeHistoryMonthAsync(HistoryMonthSnapshot remote, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(remote);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var tracks = await db.Tracks.ToDictionaryAsync(t => t.Id, StringComparer.Ordinal, cancellationToken);
        UpsertTracks(db, tracks, remote.Tracks);
        var added = await AddMissingPlaysAsync(db, tracks, remote.Plays, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return added;
    }

    public async Task<IReadOnlyDictionary<string, SyncFileState>> GetFileStatesAsync(string accountId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.SyncFileStates.AsNoTracking().Where(s => s.AccountId == accountId).ToListAsync(cancellationToken);
        return rows.ToDictionary(s => s.Name, s => new SyncFileState(s.Name, s.RemoteVersion, s.Fingerprint), StringComparer.Ordinal);
    }

    public async Task SaveFileStateAsync(string accountId, SyncFileState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var row = await db.SyncFileStates.FindAsync([accountId, state.Name], cancellationToken);
        if (row is null)
        {
            db.SyncFileStates.Add(new SyncFileStateEntity { AccountId = accountId, Name = state.Name, RemoteVersion = state.RemoteVersion, Fingerprint = state.Fingerprint });
        }
        else
        {
            row.RemoteVersion = state.RemoteVersion;
            row.Fingerprint = state.Fingerprint;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> MergeAsync(LibrarySnapshot remote, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(remote);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // One transaction: either the whole merge is saved or nothing (e.g. if the app is killed half-way).
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // History is only ever added to, so it is merged separately (see AddMissingPlaysAsync).
        // Current files have no history here (it is in monthly files); version 1 files still do.
        var local = await ExportAsync(db, historyLimit: 0, cancellationToken);
        var merged = LibrarySnapshotMerger.Merge(local, remote with { History = [] });

        // Tracks first: likes, playlist entries and plays refer to them (foreign keys).
        var tracks = await db.Tracks.ToDictionaryAsync(t => t.Id, StringComparer.Ordinal, cancellationToken);
        var changed = UpsertTracks(db, tracks, remote.Tracks);
        changed |= await ApplyLikesAsync(db, tracks, merged.Likes, cancellationToken);
        changed |= await ApplyPlaylistsAsync(db, tracks, merged.Playlists, cancellationToken);
        changed |= await ApplySearchesAsync(db, merged.SearchHistory, cancellationToken);
        changed |= await ApplySettingsAsync(db, merged.Settings, cancellationToken);
        changed |= await ApplySessionsAsync(db, merged.Sessions, cancellationToken);
        await ApplyTombstonesAsync(db, merged.Tombstones, cancellationToken);
        changed |= await AddMissingPlaysAsync(db, tracks, remote.History, cancellationToken) > 0;

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return changed;
    }

    private static async Task<LibrarySnapshot> ExportAsync(LibraryDbContext db, int historyLimit, CancellationToken cancellationToken)
    {
        var likes = await db.LikedTracks
            .AsNoTracking()
            .Select(l => new { l.TrackId, l.LikedAtUtc })
            .ToListAsync(cancellationToken);

        var playlists = await db.Playlists.AsNoTracking().ToListAsync(cancellationToken);
        var entries = (await db.PlaylistTracks
                .AsNoTracking()
                .Select(t => new { t.PlaylistId, t.TrackId, t.Position })
                .ToListAsync(cancellationToken))
            .GroupBy(t => t.PlaylistId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(t => t.Position).Select(t => t.TrackId).ToList(), StringComparer.Ordinal);

        var history = await db.History
            .AsNoTracking()
            .OrderByDescending(h => h.PlayedAtUtc)
            .Take(historyLimit)
            .Select(h => new { h.TrackId, h.PlayedAtUtc })
            .ToListAsync(cancellationToken);

        var tombstones = await db.SyncTombstones.AsNoTracking().ToListAsync(cancellationToken);
        var searches = await db.SearchHistory.AsNoTracking().ToListAsync(cancellationToken);
        var settings = await db.Settings.AsNoTracking().ToListAsync(cancellationToken);
        var sessions = await db.PlaybackSessions.AsNoTracking().ToListAsync(cancellationToken);

        var snapshot = new LibrarySnapshot
        {
            Likes = likes
                .Select(l => new SyncedLike(l.TrackId, Utc(l.LikedAtUtc)))
                .OrderBy(l => l.TrackId, StringComparer.Ordinal)
                .ToList(),
            Playlists = playlists
                .Select(p => new SyncedPlaylist(p.Id, p.Name, Utc(p.CreatedAtUtc), Utc(p.UpdatedAtUtc), entries.GetValueOrDefault(p.Id) ?? []))
                .OrderBy(p => p.Id, StringComparer.Ordinal)
                .ToList(),
            History = history
                .Select(h => new SyncedPlay(h.TrackId, Utc(h.PlayedAtUtc)))
                .OrderByDescending(h => h.PlayedAtUtc)
                .ThenBy(h => h.TrackId, StringComparer.Ordinal)
                .ToList(),
            Tombstones = tombstones
                .Select(t => new SyncTombstone(t.Kind, t.ItemId, Utc(t.DeletedAtUtc)))
                .OrderBy(t => t.Kind)
                .ThenBy(t => t.Id, StringComparer.Ordinal)
                .ToList(),
            SearchHistory = searches
                .Select(s => new SyncedSearch(s.Query, Utc(s.SearchedAtUtc)))
                .OrderByDescending(s => s.SearchedAtUtc)
                .ThenBy(s => s.Query, StringComparer.Ordinal)
                .Take(RecentSearches.MaxCount)
                .ToList(),
            Settings = settings
                .Select(s => new SyncedSetting(s.Key, s.Value, Utc(s.UpdatedAtUtc)))
                .OrderBy(s => s.Key, StringComparer.Ordinal)
                .ToList(),
            Sessions = sessions
                .Select(s => new SyncedSession(s.DeviceId, s.DeviceName, s.TrackIdList, s.Position, Utc(s.UpdatedAtUtc)))
                .OrderBy(s => s.DeviceId, StringComparer.Ordinal)
                .ToList(),
        };

        // Only the tracks the snapshot refers to.
        var used = snapshot.Likes.Select(l => l.TrackId)
            .Concat(snapshot.Playlists.SelectMany(p => p.TrackIds))
            .Concat(snapshot.History.Select(h => h.TrackId))
            .Concat(snapshot.Sessions.SelectMany(s => s.TrackIds))
            .ToHashSet(StringComparer.Ordinal);
        var allTracks = await db.Tracks.AsNoTracking().ToListAsync(cancellationToken);

        return snapshot with
        {
            Tracks = allTracks
                .Where(t => used.Contains(t.Id))
                .Select(t => t.ToModel())
                .OrderBy(t => t.Id, StringComparer.Ordinal)
                .ToList(),
        };
    }

    // SQLite keeps no time zone, so EF reads dates back as "Unspecified"; they are all UTC.
    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    // The cloud copy of the metadata wins, but missing details never erase known ones.
    private static bool UpsertTracks(LibraryDbContext db, Dictionary<string, TrackEntity> known, IEnumerable<Track> remote)
    {
        var changed = false;

        // Another device may still send the path of a downloaded cover (older versions saved it).
        foreach (var original in remote)
        {
            if (known.TryGetValue(original.Id, out var entity))
            {
                var track = TrackStore.ForUpdate(original);
                var current = entity.ToModel();
                var updated = track with
                {
                    Duration = track.Duration == TimeSpan.Zero ? current.Duration : track.Duration,
                    ThumbnailUrl = track.ThumbnailUrl ?? current.ThumbnailUrl,
                    Album = track.Album ?? current.Album,
                };

                // Records compare by value, so this is "did any field change".
                if (updated != current)
                {
                    entity.UpdateFrom(updated);
                    changed = true;
                }
            }
            else
            {
                var added = TrackEntity.FromModel(TrackStore.ForNewRow(original));
                db.Tracks.Add(added);
                known[original.Id] = added;
                changed = true;
            }
        }

        return changed;
    }

    private static async Task<bool> ApplyLikesAsync(LibraryDbContext db, Dictionary<string, TrackEntity> tracks, IReadOnlyList<SyncedLike> likes, CancellationToken cancellationToken)
    {
        var changed = false;
        var wanted = likes.ToDictionary(l => l.TrackId, StringComparer.Ordinal);

        foreach (var like in await db.LikedTracks.ToListAsync(cancellationToken))
        {
            if (!wanted.Remove(like.TrackId, out var merged))
            {
                db.LikedTracks.Remove(like);
                changed = true;
            }
            else if (like.LikedAtUtc != merged.LikedAtUtc)
            {
                like.LikedAtUtc = merged.LikedAtUtc;
                changed = true;
            }
        }

        // What is left are likes made on another device.
        foreach (var like in wanted.Values.Where(l => tracks.ContainsKey(l.TrackId)))
        {
            db.LikedTracks.Add(new LikedTrackEntity { TrackId = like.TrackId, LikedAtUtc = like.LikedAtUtc });
            changed = true;
        }

        return changed;
    }

    private static async Task<bool> ApplyPlaylistsAsync(LibraryDbContext db, Dictionary<string, TrackEntity> tracks, IReadOnlyList<SyncedPlaylist> playlists, CancellationToken cancellationToken)
    {
        var changed = false;
        var wanted = playlists.ToDictionary(p => p.Id, StringComparer.Ordinal);

        foreach (var playlist in await db.Playlists.Include(p => p.Tracks).ToListAsync(cancellationToken))
        {
            if (!wanted.Remove(playlist.Id, out var merged))
            {
                // Deleted on another device (the entries go with it: cascade delete).
                db.Playlists.Remove(playlist);
                changed = true;
                continue;
            }

            var trackIds = playlist.Tracks.OrderBy(t => t.Position).Select(t => t.TrackId);
            if (playlist.Name == merged.Name && playlist.UpdatedAtUtc == merged.UpdatedAtUtc && trackIds.SequenceEqual(merged.TrackIds))
            {
                continue;
            }

            // The newer version wins as a whole: same name, same tracks, same order.
            playlist.Name = merged.Name;
            playlist.CreatedAtUtc = merged.CreatedAtUtc;
            playlist.UpdatedAtUtc = merged.UpdatedAtUtc;
            db.PlaylistTracks.RemoveRange(playlist.Tracks);
            playlist.Tracks.Clear();
            AddEntries(playlist, merged.TrackIds, tracks);
            changed = true;
        }

        // Playlists created on another device.
        foreach (var merged in wanted.Values)
        {
            var playlist = new PlaylistEntity
            {
                Id = merged.Id,
                Name = merged.Name,
                CreatedAtUtc = merged.CreatedAtUtc,
                UpdatedAtUtc = merged.UpdatedAtUtc,
            };
            AddEntries(playlist, merged.TrackIds, tracks);
            db.Playlists.Add(playlist);
            changed = true;
        }

        return changed;
    }

    private static void AddEntries(PlaylistEntity playlist, IEnumerable<string> trackIds, Dictionary<string, TrackEntity> tracks)
    {
        var position = 0;
        foreach (var trackId in trackIds.Where(tracks.ContainsKey).Distinct(StringComparer.Ordinal))
        {
            playlist.Tracks.Add(new PlaylistTrackEntity { PlaylistId = playlist.Id, TrackId = trackId, Position = position++ });
        }
    }

    private static async Task<bool> ApplySearchesAsync(LibraryDbContext db, IReadOnlyList<SyncedSearch> searches, CancellationToken cancellationToken)
    {
        var changed = false;
        var wanted = searches.ToDictionary(s => RecentSearches.Key(s.Query), StringComparer.Ordinal);

        foreach (var row in await db.SearchHistory.ToListAsync(cancellationToken))
        {
            if (!wanted.Remove(row.Key, out var merged))
            {
                db.SearchHistory.Remove(row);
                changed = true;
            }
            else if (row.Query != merged.Query || row.SearchedAtUtc != merged.SearchedAtUtc)
            {
                row.Query = merged.Query;
                row.SearchedAtUtc = merged.SearchedAtUtc;
                changed = true;
            }
        }

        foreach (var (key, merged) in wanted)
        {
            db.SearchHistory.Add(new SearchHistoryEntity { Key = key, Query = merged.Query, SearchedAtUtc = merged.SearchedAtUtc });
            changed = true;
        }

        return changed;
    }

    private static async Task<bool> ApplySettingsAsync(LibraryDbContext db, IReadOnlyList<SyncedSetting> settings, CancellationToken cancellationToken)
    {
        var changed = false;
        var wanted = settings.ToDictionary(s => s.Key, StringComparer.Ordinal);

        foreach (var row in await db.Settings.ToListAsync(cancellationToken))
        {
            if (wanted.Remove(row.Key, out var merged) && (row.Value != merged.Value || row.UpdatedAtUtc != merged.UpdatedAtUtc))
            {
                row.Value = merged.Value;
                row.UpdatedAtUtc = merged.UpdatedAtUtc;
                changed = true;
            }
        }

        foreach (var merged in wanted.Values)
        {
            db.Settings.Add(new SettingEntity { Key = merged.Key, Value = merged.Value, UpdatedAtUtc = merged.UpdatedAtUtc });
            changed = true;
        }

        return changed;
    }

    private static async Task<bool> ApplySessionsAsync(LibraryDbContext db, IReadOnlyList<SyncedSession> sessions, CancellationToken cancellationToken)
    {
        var changed = false;
        var rows = await db.PlaybackSessions.ToDictionaryAsync(s => s.DeviceId, StringComparer.Ordinal, cancellationToken);

        foreach (var merged in sessions)
        {
            var trackIds = string.Join(',', merged.TrackIds);
            if (!rows.TryGetValue(merged.DeviceId, out var row))
            {
                row = new PlaybackSessionEntity { DeviceId = merged.DeviceId, DeviceName = merged.DeviceName, TrackIds = trackIds };
                db.PlaybackSessions.Add(row);
            }
            else if (row.DeviceName == merged.DeviceName && row.TrackIds == trackIds && row.Position == merged.Position && row.UpdatedAtUtc == merged.UpdatedAtUtc)
            {
                continue;
            }

            row.DeviceName = merged.DeviceName;
            row.TrackIds = trackIds;
            row.Position = merged.Position;
            row.UpdatedAtUtc = merged.UpdatedAtUtc;
            changed = true;
        }

        return changed;
    }

    // Deletion markers are bookkeeping: changing them changes nothing the user sees.
    private static async Task ApplyTombstonesAsync(LibraryDbContext db, IReadOnlyList<SyncTombstone> tombstones, CancellationToken cancellationToken)
    {
        var wanted = tombstones.ToDictionary(t => (t.Kind, t.Id));

        foreach (var tombstone in await db.SyncTombstones.ToListAsync(cancellationToken))
        {
            if (!wanted.Remove((tombstone.Kind, tombstone.ItemId), out var merged))
            {
                db.SyncTombstones.Remove(tombstone);
            }
            else if (tombstone.DeletedAtUtc != merged.DeletedAtUtc)
            {
                tombstone.DeletedAtUtc = merged.DeletedAtUtc;
            }
        }

        foreach (var merged in wanted.Values)
        {
            db.SyncTombstones.Add(new SyncTombstoneEntity { Kind = merged.Kind, ItemId = merged.Id, DeletedAtUtc = merged.DeletedAtUtc });
        }
    }

    private static async Task<int> AddMissingPlaysAsync(LibraryDbContext db, Dictionary<string, TrackEntity> tracks, IReadOnlyList<SyncedPlay> plays, CancellationToken cancellationToken)
    {
        if (plays.Count == 0)
        {
            return 0;
        }

        // Only the local plays from the same period can be duplicates.
        var oldest = plays.Min(p => p.PlayedAtUtc);
        var known = (await db.History
                .Where(h => h.PlayedAtUtc >= oldest)
                .Select(h => new { h.TrackId, h.PlayedAtUtc })
                .ToListAsync(cancellationToken))
            .Select(h => (h.TrackId, h.PlayedAtUtc))
            .ToHashSet();

        var added = 0;
        foreach (var play in plays)
        {
            if (tracks.ContainsKey(play.TrackId) && known.Add((play.TrackId, play.PlayedAtUtc)))
            {
                db.History.Add(new HistoryEntryEntity { TrackId = play.TrackId, PlayedAtUtc = play.PlayedAtUtc });
                added++;
            }
        }

        return added;
    }
}
