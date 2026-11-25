using Microsoft.EntityFrameworkCore;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.Data.Entities;

namespace YtMusicPlayer.Data;

/// <summary><see cref="IPlaylistRepository"/> in the local SQLite database.</summary>
public sealed class SqlitePlaylistRepository(IDbContextFactory<LibraryDbContext> contextFactory, TimeProvider time, LibraryChangeNotifier changes) : IPlaylistRepository
{
    public async Task<IReadOnlyList<PlaylistInfo>> GetPlaylistsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // Projection: only the columns the list needs, computed by SQLite.
        var rows = await db.Playlists
            .AsNoTracking()
            .OrderByDescending(p => p.UpdatedAtUtc)
            .Select(p => new
            {
                p.Id,
                p.Name,
                Count = p.Tracks.Count,
                Cover = p.Tracks.OrderBy(t => t.Position).Select(t => t.Track.ThumbnailUrl).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        return rows.Select(r => new PlaylistInfo(r.Id, r.Name, r.Count, r.Cover, PlaylistSource.Local)).ToList();
    }

    public async Task<Playlist?> GetAsync(string playlistId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var playlist = await db.Playlists
            .AsNoTracking()
            .Include(p => p.Tracks.OrderBy(t => t.Position))
            .ThenInclude(t => t.Track)
            .FirstOrDefaultAsync(p => p.Id == playlistId, cancellationToken);

        if (playlist is null)
        {
            return null;
        }

        var tracks = playlist.Tracks.Select(t => t.Track.ToModel()).ToList();
        return new Playlist(playlist.Id, playlist.Name, tracks, PlaylistSource.Local, tracks.FirstOrDefault()?.ThumbnailUrl);
    }

    public async Task<string> CreateAsync(string name, IEnumerable<Track> tracks, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(tracks);

        var list = tracks.DistinctBy(t => t.Id).ToList();
        var now = time.GetUtcNow().UtcDateTime;
        var playlist = new PlaylistEntity
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name.Trim(),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await TrackStore.UpsertAsync(db, list, cancellationToken);
        playlist.Tracks.AddRange(list.Select((t, i) => new PlaylistTrackEntity { PlaylistId = playlist.Id, TrackId = t.Id, Position = i }));
        db.Playlists.Add(playlist);
        await db.SaveChangesAsync(cancellationToken);
        changes.NotifyChanged();
        return playlist.Id;
    }

    public async Task RenameAsync(string playlistId, string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // ExecuteUpdate: one SQL UPDATE without loading the row first.
        var updated = await db.Playlists
            .Where(p => p.Id == playlistId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(p => p.Name, name.Trim())
                .SetProperty(p => p.UpdatedAtUtc, time.GetUtcNow().UtcDateTime), cancellationToken);

        if (updated > 0)
        {
            changes.NotifyChanged();
        }
    }

    public async Task DeleteAsync(string playlistId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await db.PlaylistTracks.Where(t => t.PlaylistId == playlistId).ExecuteDeleteAsync(cancellationToken);
        if (await db.Playlists.Where(p => p.Id == playlistId).ExecuteDeleteAsync(cancellationToken) == 0)
        {
            return;
        }

        await Tombstones.MarkDeletedAsync(db, SyncItemKind.Playlist, playlistId, time.GetUtcNow().UtcDateTime, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        changes.NotifyChanged();
    }

    public async Task<int> AddTracksAsync(string playlistId, IEnumerable<Track> tracks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tracks);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var playlist = await db.Playlists.Include(p => p.Tracks).FirstOrDefaultAsync(p => p.Id == playlistId, cancellationToken)
            ?? throw new InvalidOperationException("The playlist no longer exists.");

        var present = playlist.Tracks.Select(t => t.TrackId).ToHashSet(StringComparer.Ordinal);
        var toAdd = tracks.Where(t => present.Add(t.Id)).ToList();
        if (toAdd.Count == 0)
        {
            return 0;
        }

        await TrackStore.UpsertAsync(db, toAdd, cancellationToken);
        var next = playlist.Tracks.Count == 0 ? 0 : playlist.Tracks.Max(t => t.Position) + 1;
        foreach (var track in toAdd)
        {
            playlist.Tracks.Add(new PlaylistTrackEntity { PlaylistId = playlistId, TrackId = track.Id, Position = next++ });
        }

        playlist.UpdatedAtUtc = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);
        changes.NotifyChanged();
        return toAdd.Count;
    }

    public async Task RemoveTrackAsync(string playlistId, string trackId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await db.PlaylistTracks.Where(t => t.PlaylistId == playlistId && t.TrackId == trackId).ExecuteDeleteAsync(cancellationToken);
        await TouchAsync(db, playlistId, cancellationToken);
        changes.NotifyChanged();
    }

    public async Task ReorderAsync(string playlistId, IReadOnlyList<string> orderedTrackIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderedTrackIds);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var entries = await db.PlaylistTracks.Where(t => t.PlaylistId == playlistId).ToListAsync(cancellationToken);

        var positions = orderedTrackIds
            .Select((id, index) => (id, index))
            .GroupBy(x => x.id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().index, StringComparer.Ordinal);

        // Tracks missing from the new order (should not happen) keep their relative order at the end.
        foreach (var entry in entries.OrderBy(e => e.Position))
        {
            entry.Position = positions.TryGetValue(entry.TrackId, out var position) ? position : positions.Count + entry.Position;
        }

        await db.SaveChangesAsync(cancellationToken);
        await TouchAsync(db, playlistId, cancellationToken);
        changes.NotifyChanged();
    }

    private Task<int> TouchAsync(LibraryDbContext db, string playlistId, CancellationToken cancellationToken) =>
        db.Playlists
            .Where(p => p.Id == playlistId)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.UpdatedAtUtc, time.GetUtcNow().UtcDateTime), cancellationToken);
}
