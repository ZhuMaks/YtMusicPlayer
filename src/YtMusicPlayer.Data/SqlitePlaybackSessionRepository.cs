using Microsoft.EntityFrameworkCore;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Data.Entities;

namespace YtMusicPlayer.Data;

/// <summary><see cref="IPlaybackSessionRepository"/> in the local SQLite database.</summary>
public sealed class SqlitePlaybackSessionRepository(IDbContextFactory<LibraryDbContext> contextFactory, LibraryChangeNotifier changes)
    : IPlaybackSessionRepository
{
    public async Task SaveAsync(PlaybackSession session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await TrackStore.UpsertAsync(db, session.Tracks, cancellationToken);

        var trackIds = string.Join(',', session.Tracks.Select(t => t.Id));
        var row = await db.PlaybackSessions.FindAsync([session.DeviceId], cancellationToken);
        if (row is null)
        {
            row = new PlaybackSessionEntity { DeviceId = session.DeviceId, DeviceName = session.DeviceName, TrackIds = trackIds };
            db.PlaybackSessions.Add(row);
        }

        row.DeviceName = session.DeviceName;
        row.TrackIds = trackIds;
        row.Position = session.Position;
        row.UpdatedAtUtc = session.UpdatedAt.UtcDateTime;

        await db.SaveChangesAsync(cancellationToken);
        changes.NotifyChanged();
    }

    public async Task<IReadOnlyList<PlaybackSession>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.PlaybackSessions.AsNoTracking().ToListAsync(cancellationToken);

        var ids = rows.SelectMany(r => r.TrackIdList).Distinct(StringComparer.Ordinal).ToList();
        var tracks = await db.Tracks.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, StringComparer.Ordinal, cancellationToken);

        return rows
            .Select(r => new PlaybackSession(
                r.DeviceId,
                r.DeviceName,
                r.TrackIdList.Where(tracks.ContainsKey).Select(id => tracks[id].ToModel()).ToList(),
                r.Position,
                new DateTimeOffset(DateTime.SpecifyKind(r.UpdatedAtUtc, DateTimeKind.Utc))))
            .ToList();
    }
}
