using Microsoft.EntityFrameworkCore;
using YtMusicPlayer.Data.Entities;

namespace YtMusicPlayer.Data;

/// <summary>EF Core session over the local library database.</summary>
public sealed class LibraryDbContext(DbContextOptions<LibraryDbContext> options) : DbContext(options)
{
    public DbSet<TrackEntity> Tracks => Set<TrackEntity>();

    public DbSet<LikedTrackEntity> LikedTracks => Set<LikedTrackEntity>();

    public DbSet<HistoryEntryEntity> History => Set<HistoryEntryEntity>();

    public DbSet<PlaylistEntity> Playlists => Set<PlaylistEntity>();

    public DbSet<PlaylistTrackEntity> PlaylistTracks => Set<PlaylistTrackEntity>();

    public DbSet<SyncTombstoneEntity> SyncTombstones => Set<SyncTombstoneEntity>();

    public DbSet<SyncFileStateEntity> SyncFileStates => Set<SyncFileStateEntity>();

    public DbSet<SearchHistoryEntity> SearchHistory => Set<SearchHistoryEntity>();

    public DbSet<SettingEntity> Settings => Set<SettingEntity>();

    public DbSet<PlaybackSessionEntity> PlaybackSessions => Set<PlaybackSessionEntity>();

    public DbSet<DownloadEntity> Downloads => Set<DownloadEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<TrackEntity>(track =>
        {
            track.HasKey(t => t.Id);
        });

        modelBuilder.Entity<LikedTrackEntity>(liked =>
        {
            liked.HasKey(l => l.TrackId);
            liked.HasOne(l => l.Track).WithMany().HasForeignKey(l => l.TrackId);
            liked.HasIndex(l => l.LikedAtUtc);
        });

        modelBuilder.Entity<HistoryEntryEntity>(history =>
        {
            history.HasKey(h => h.Id);
            history.HasOne(h => h.Track).WithMany().HasForeignKey(h => h.TrackId);
            history.HasIndex(h => h.PlayedAtUtc);
        });

        // Keep in sync with LibraryDatabaseMigrator.UpgradeTo4, which creates the same tables
        // in databases from older app versions.
        modelBuilder.Entity<PlaylistEntity>(playlist =>
        {
            playlist.HasKey(p => p.Id);
            playlist.HasMany(p => p.Tracks).WithOne().HasForeignKey(t => t.PlaylistId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PlaylistTrackEntity>(entry =>
        {
            entry.HasKey(e => e.Id);
            entry.HasOne(e => e.Track).WithMany().HasForeignKey(e => e.TrackId);
            entry.HasIndex(e => new { e.PlaylistId, e.Position });
        });

        // Keep in sync with LibraryDatabaseMigrator.UpgradeTo5.
        modelBuilder.Entity<SyncTombstoneEntity>(tombstone =>
        {
            tombstone.HasKey(t => new { t.Kind, t.ItemId });
        });

        // Keep in sync with LibraryDatabaseMigrator.UpgradeTo6.
        modelBuilder.Entity<SyncFileStateEntity>(state =>
        {
            state.HasKey(s => new { s.AccountId, s.Name });
        });

        // Keep in sync with LibraryDatabaseMigrator.UpgradeTo7.
        modelBuilder.Entity<SearchHistoryEntity>(search =>
        {
            search.HasKey(s => s.Key);
        });

        modelBuilder.Entity<SettingEntity>(setting =>
        {
            setting.HasKey(s => s.Key);
        });

        // Keep in sync with LibraryDatabaseMigrator.UpgradeTo8.
        modelBuilder.Entity<PlaybackSessionEntity>(session =>
        {
            session.HasKey(s => s.DeviceId);
            session.Ignore(s => s.TrackIdList);
        });

        // Keep in sync with LibraryDatabaseMigrator.UpgradeTo9.
        modelBuilder.Entity<DownloadEntity>(download =>
        {
            download.HasKey(d => d.TrackId);
        });
    }
}
