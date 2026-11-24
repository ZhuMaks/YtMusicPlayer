using Microsoft.EntityFrameworkCore;
using YtMusicPlayer.Data.Entities;

namespace YtMusicPlayer.Data;

/// <summary>EF Core session over the local library database.</summary>
public sealed class LibraryDbContext(DbContextOptions<LibraryDbContext> options) : DbContext(options)
{
    public DbSet<TrackEntity> Tracks => Set<TrackEntity>();

    public DbSet<LikedTrackEntity> LikedTracks => Set<LikedTrackEntity>();

    public DbSet<HistoryEntryEntity> History => Set<HistoryEntryEntity>();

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
            history.HasIndex(h => h.Source);
        });
    }
}
