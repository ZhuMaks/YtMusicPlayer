using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore;

namespace YtMusicPlayer.Data;

/// <summary>
/// Creates the database on first launch and upgrades older databases step by step.
/// </summary>
/// <remarks>
/// SQLite keeps a free integer in every database file, <c>PRAGMA user_version</c>; it stores
/// the schema version here. A new database is created from the current EF model and stamped
/// with <see cref="CurrentVersion"/>; an older one runs the missing upgrade steps in order.
/// (EF Core migrations do the same at a larger scale; they need the dotnet-ef tool to generate.)
/// </remarks>
internal static class LibraryDatabaseMigrator
{
    /// <summary>Version of the schema described by <see cref="LibraryDbContext"/>.</summary>
    public const int CurrentVersion = 11;

    public static void Migrate(LibraryDbContext db)
    {
        var created = db.Database.EnsureCreated();
        var connection = db.Database.GetDbConnection();
        db.Database.OpenConnection();
        try
        {
            UseWriteAheadLog(db);

            if (created)
            {
                SetVersion(connection, CurrentVersion);
                return;
            }

            var version = GetVersion(connection);
            if (version < 2)
            {
                UpgradeTo2(db);
                SetVersion(connection, 2);
            }

            if (version < 3)
            {
                UpgradeTo3(db);
                SetVersion(connection, 3);
            }

            if (version < 4)
            {
                UpgradeTo4(db);
                SetVersion(connection, 4);
            }

            if (version < 5)
            {
                UpgradeTo5(db);
                SetVersion(connection, 5);
            }

            if (version < 6)
            {
                UpgradeTo6(db);
                SetVersion(connection, 6);
            }

            if (version < 7)
            {
                UpgradeTo7(db);
                SetVersion(connection, 7);
            }

            if (version < 8)
            {
                UpgradeTo8(db);
                SetVersion(connection, 8);
            }

            if (version < 9)
            {
                UpgradeTo9(db);
                SetVersion(connection, 9);
            }

            if (version < 10)
            {
                UpgradeTo10(db);
                SetVersion(connection, 10);
            }

            if (version < 11)
            {
                UpgradeTo11(db);
                SetVersion(connection, 11);
            }
        }
        finally
        {
            db.Database.CloseConnection();
        }
    }

    // v2 (historical): history entries got a Source column to tell app plays from an imported history.
    private static void UpgradeTo2(LibraryDbContext db)
    {
        using var transaction = db.Database.BeginTransaction();

        db.Database.ExecuteSqlRaw("ALTER TABLE History ADD COLUMN Source INTEGER NOT NULL DEFAULT 0;");
        db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_History_Source ON History (Source);");

        // Databases from v1 may already contain a Takeout import, then untagged. In v1 the import
        // always came after using the app, so the very first history row (lowest Id) is a play in
        // the app, and nothing played in the app can be older than it. Imported tracks also have
        // no duration (Takeout does not contain it).
        db.Database.ExecuteSqlRaw("""
            UPDATE History SET Source = 1
            WHERE PlayedAtUtc < (SELECT PlayedAtUtc FROM History ORDER BY Id LIMIT 1)
               OR TrackId IN (SELECT Id FROM Tracks WHERE Duration = '00:00:00');
            """);

        // 16:9 covers without black bars (hqdefault is 4:3 with letterboxing).
        db.Database.ExecuteSqlRaw("UPDATE Tracks SET ThumbnailUrl = replace(ThumbnailUrl, '/hqdefault.jpg', '/mqdefault.jpg');");

        transaction.Commit();
    }

    // v3: the history import was dropped from the app. Imported plays (and tracks known only from
    // them) are deleted, so they no longer shape recommendations, and the Source column goes away.
    private static void UpgradeTo3(LibraryDbContext db)
    {
        using var transaction = db.Database.BeginTransaction();

        db.Database.ExecuteSqlRaw("DELETE FROM History WHERE Source = 1;");
        db.Database.ExecuteSqlRaw("""
            DELETE FROM Tracks
            WHERE Id NOT IN (SELECT TrackId FROM History)
              AND Id NOT IN (SELECT TrackId FROM LikedTracks);
            """);
        db.Database.ExecuteSqlRaw("DROP INDEX IF EXISTS IX_History_Source;");
        db.Database.ExecuteSqlRaw("ALTER TABLE History DROP COLUMN Source;");

        transaction.Commit();
    }

    // v4: own playlists. The SQL matches what EF would create from the model
    // (same table, column, key and index names), so old and new databases are identical.
    private static void UpgradeTo4(LibraryDbContext db)
    {
        using var transaction = db.Database.BeginTransaction();

        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "Playlists" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_Playlists" PRIMARY KEY,
                "Name" TEXT NOT NULL,
                "CreatedAtUtc" TEXT NOT NULL,
                "UpdatedAtUtc" TEXT NOT NULL);
            """);
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "PlaylistTracks" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_PlaylistTracks" PRIMARY KEY AUTOINCREMENT,
                "PlaylistId" TEXT NOT NULL,
                "TrackId" TEXT NOT NULL,
                "Position" INTEGER NOT NULL,
                CONSTRAINT "FK_PlaylistTracks_Playlists_PlaylistId" FOREIGN KEY ("PlaylistId") REFERENCES "Playlists" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_PlaylistTracks_Tracks_TrackId" FOREIGN KEY ("TrackId") REFERENCES "Tracks" ("Id") ON DELETE CASCADE);
            """);
        db.Database.ExecuteSqlRaw("""CREATE INDEX IF NOT EXISTS "IX_PlaylistTracks_PlaylistId_Position" ON "PlaylistTracks" ("PlaylistId", "Position");""");
        db.Database.ExecuteSqlRaw("""CREATE INDEX IF NOT EXISTS "IX_PlaylistTracks_TrackId" ON "PlaylistTracks" ("TrackId");""");

        transaction.Commit();
    }

    // v5: library sync. Deletion markers ("tombstones"), so a deletion reaches the other devices.
    private static void UpgradeTo5(LibraryDbContext db)
    {
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "SyncTombstones" (
                "Kind" INTEGER NOT NULL,
                "ItemId" TEXT NOT NULL,
                "DeletedAtUtc" TEXT NOT NULL,
                CONSTRAINT "PK_SyncTombstones" PRIMARY KEY ("Kind", "ItemId"));
            """);
    }

    // v6: the state of each cloud sync file, so unchanged files are skipped (history is synced per month).
    private static void UpgradeTo6(LibraryDbContext db)
    {
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "SyncFileStates" (
                "AccountId" TEXT NOT NULL,
                "Name" TEXT NOT NULL,
                "RemoteVersion" INTEGER NOT NULL,
                "Fingerprint" TEXT NOT NULL,
                CONSTRAINT "PK_SyncFileStates" PRIMARY KEY ("AccountId", "Name"));
            """);
    }

    // v7: search history and synced settings move from the device preferences into the library.
    private static void UpgradeTo7(LibraryDbContext db)
    {
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "SearchHistory" (
                "Key" TEXT NOT NULL CONSTRAINT "PK_SearchHistory" PRIMARY KEY,
                "Query" TEXT NOT NULL,
                "SearchedAtUtc" TEXT NOT NULL);
            """);
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "Settings" (
                "Key" TEXT NOT NULL CONSTRAINT "PK_Settings" PRIMARY KEY,
                "Value" TEXT NOT NULL,
                "UpdatedAtUtc" TEXT NOT NULL);
            """);
    }

    // v8: playback sessions ("continue on another device").
    private static void UpgradeTo8(LibraryDbContext db)
    {
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "PlaybackSessions" (
                "DeviceId" TEXT NOT NULL CONSTRAINT "PK_PlaybackSessions" PRIMARY KEY,
                "DeviceName" TEXT NOT NULL,
                "TrackIds" TEXT NOT NULL,
                "Position" TEXT NOT NULL,
                "UpdatedAtUtc" TEXT NOT NULL);
            """);
    }

    // v9: tracks downloaded to this device.
    private static void UpgradeTo9(LibraryDbContext db)
    {
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "Downloads" (
                "TrackId" TEXT NOT NULL CONSTRAINT "PK_Downloads" PRIMARY KEY,
                "Title" TEXT NOT NULL,
                "Artist" TEXT NOT NULL,
                "Duration" TEXT NOT NULL,
                "ThumbnailUrl" TEXT NULL,
                "FilePath" TEXT NOT NULL,
                "SizeBytes" INTEGER NOT NULL,
                "DownloadedAtUtc" TEXT NOT NULL);
            """);
    }

    // v10: downloads made by the smart cache are marked, so it removes only its own.
    private static void UpgradeTo10(LibraryDbContext db) =>
        db.Database.ExecuteSqlRaw("""ALTER TABLE "Downloads" ADD COLUMN "IsAutomatic" INTEGER NOT NULL DEFAULT 0;""");

    // v11: covers of tracks that were played from the downloads had been saved as the path of the
    // downloaded picture on that phone; synced to other devices, the path led nowhere and the cover
    // (and every mix starting with that track) stayed empty. Tracks keep web covers only, see
    // TrackStore; the downloads keep their own copy of the local cover.
    private static void UpgradeTo11(LibraryDbContext db) =>
        db.Database.ExecuteSqlRaw("""
            UPDATE Tracks SET ThumbnailUrl = 'https://i.ytimg.com/vi/' || Id || '/mqdefault.jpg'
            WHERE ThumbnailUrl IS NOT NULL AND ThumbnailUrl NOT LIKE 'http%';
            """);

    /// <remarks>
    /// In SQLite's default mode a write locks the whole file, so a long write (the sync merging
    /// months of history) made every read wait - on the UI thread that froze the app until Android
    /// closed it. In WAL mode ("write-ahead log") readers and the writer no longer wait for each
    /// other, and writes are faster too. The setting is stored in the database file itself.
    /// </remarks>
    private static void UseWriteAheadLog(LibraryDbContext db) =>
        db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");

    private static int GetVersion(DbConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static void SetVersion(DbConnection connection, int version)
    {
        using var command = connection.CreateCommand();

        // PRAGMA does not accept parameters; the value is an int constant from this class.
        command.CommandText = $"PRAGMA user_version = {version.ToString(CultureInfo.InvariantCulture)};";
        command.ExecuteNonQuery();
    }
}
