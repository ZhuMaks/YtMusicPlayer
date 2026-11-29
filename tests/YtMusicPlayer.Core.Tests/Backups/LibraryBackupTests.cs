using System.IO.Compression;
using System.Text;
using YtMusicPlayer.Core.Backups;
using YtMusicPlayer.Core.Models;
using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.Core.Tests.Fakes;

namespace YtMusicPlayer.Core.Tests.Backups;

public sealed class LibraryBackupTests
{
    private static readonly DateTime s_now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Track s_a = new("aaaaaaaaaaa", "Song A", "Artist", TimeSpan.FromMinutes(3));
    private static readonly Track s_b = new("bbbbbbbbbbb", "Song B", "Artist", TimeSpan.FromMinutes(4));

    private static FakeSyncRepository FullLibrary()
    {
        var repository = new FakeSyncRepository
        {
            Library = new LibrarySnapshot
            {
                Tracks = [s_a, s_b],
                Likes = [new SyncedLike(s_a.Id, s_now.AddDays(-3))],
                Playlists = [new SyncedPlaylist("p1", "Evening", s_now.AddDays(-10), s_now.AddDays(-1), [s_b.Id, s_a.Id])],
                SearchHistory = [new SyncedSearch("lofi", s_now.AddDays(-2))],
                Settings = [new SyncedSetting("autoplay", "true", s_now.AddDays(-5))],
            },
        };
        repository.AddPlay(s_a, new DateTime(2026, 10, 3, 8, 0, 0, DateTimeKind.Utc));
        repository.AddPlay(s_b, new DateTime(2026, 11, 20, 9, 0, 0, DateTimeKind.Utc));
        repository.AddPlay(s_a, new DateTime(2026, 11, 21, 9, 0, 0, DateTimeKind.Utc));
        return repository;
    }

    private static async Task<MemoryStream> BackupOf(FakeSyncRepository repository)
    {
        var file = new MemoryStream();
        await LibraryBackup.WriteAsync(repository, file, "1.0.0", s_now);
        file.Position = 0;
        return file;
    }

    [Fact]
    public async Task Write_DescribesWhatIsInTheFile()
    {
        var manifest = await LibraryBackup.WriteAsync(FullLibrary(), new MemoryStream(), "1.0.0", s_now);

        Assert.Equal(1, manifest.Likes);
        Assert.Equal(1, manifest.Playlists);
        Assert.Equal(3, manifest.Plays);
        Assert.Equal(["2026-10", "2026-11"], manifest.Months);
        Assert.Equal("1.0.0", manifest.AppVersion);
        Assert.Equal(s_now, manifest.CreatedAtUtc);
    }

    [Fact]
    public async Task Restore_IntoAnEmptyLibrary_BringsEverythingBack()
    {
        var file = await BackupOf(FullLibrary());
        var empty = new FakeSyncRepository();

        var result = await LibraryBackup.RestoreAsync(empty, file);

        Assert.True(result.LibraryChanged);
        Assert.Equal(3, result.PlaysAdded);
        Assert.Equal(3, empty.Plays.Count);
        Assert.Single(empty.Library.Likes);
        Assert.Equal(["bbbbbbbbbbb", "aaaaaaaaaaa"], empty.Library.Playlists.Single().TrackIds);
        Assert.Equal("lofi", empty.Library.SearchHistory.Single().Query);
        Assert.Equal("true", empty.Library.Settings.Single().Value);
    }

    [Fact]
    public async Task Restore_TwiceChangesNothingTheSecondTime()
    {
        var file = await BackupOf(FullLibrary());
        var repository = new FakeSyncRepository();
        await LibraryBackup.RestoreAsync(repository, file);
        file.Position = 0;

        var again = await LibraryBackup.RestoreAsync(repository, file);

        Assert.False(again.ChangedAnything);
        Assert.Equal(3, repository.Plays.Count); // plays are never duplicated
    }

    [Fact]
    public async Task Restore_KeepsWhatIsNewerLocally()
    {
        var file = await BackupOf(FullLibrary());

        // Since the backup: the playlist was renamed and a new play happened.
        var repository = FullLibrary();
        repository.Library = repository.Library with
        {
            Playlists = [new SyncedPlaylist("p1", "Night", s_now.AddDays(-10), s_now, [s_a.Id])],
        };
        repository.AddPlay(s_b, s_now);

        var result = await LibraryBackup.RestoreAsync(repository, file);

        Assert.Equal("Night", repository.Library.Playlists.Single().Name);
        Assert.Equal(0, result.PlaysAdded);
        Assert.Equal(4, repository.Plays.Count);
    }

    [Fact]
    public async Task Restore_RefusesAFileThatIsNoBackup()
    {
        var notZip = new MemoryStream(Encoding.UTF8.GetBytes("hello"));
        await Assert.ThrowsAsync<LibraryBackupException>(() => LibraryBackup.RestoreAsync(new FakeSyncRepository(), notZip));

        var otherZip = new MemoryStream();
        using (var zip = new ZipArchive(otherZip, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntry("photo.jpg");
        }

        otherZip.Position = 0;
        await Assert.ThrowsAsync<LibraryBackupException>(() => LibraryBackup.RestoreAsync(new FakeSyncRepository(), otherZip));
    }

    [Fact]
    public async Task Restore_RefusesABackupFromANewerVersion_AndChangesNothing()
    {
        var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var writer = new StreamWriter(zip.CreateEntry("backup.json").Open()))
            {
                writer.Write("{\"formatVersion\": 99}");
            }

            using (var writer = new StreamWriter(zip.CreateEntry("library.json").Open()))
            {
                writer.Write(LibrarySnapshotSerializer.ToJson(FullLibrary().Library));
            }
        }

        file.Position = 0;
        var repository = new FakeSyncRepository();

        var error = await Assert.ThrowsAsync<LibraryBackupException>(() => LibraryBackup.RestoreAsync(repository, file));

        Assert.True(error.IsFromNewerVersion);
        Assert.Empty(repository.Library.Likes);
    }

    [Fact]
    public async Task ReadManifest_ReadsOnlyTheDescription()
    {
        var file = await BackupOf(FullLibrary());

        var manifest = LibraryBackup.ReadManifest(file);

        Assert.Equal(3, manifest.Plays);
    }
}

public sealed class AutoBackupTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ytmp-backup-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FixedTimeProvider _time = new(new DateTimeOffset(2026, 11, 1, 10, 0, 0, TimeSpan.Zero));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private AutoBackup Create() => new(_folder, new FakeSyncRepository(), _time, "1.0.0");

    [Fact]
    public async Task RunsOncePerWeek()
    {
        var backup = Create();

        Assert.NotNull(await backup.RunIfDueAsync());
        _time.Now = _time.Now.AddDays(6);
        Assert.Null(await backup.RunIfDueAsync());
        _time.Now = _time.Now.AddDays(1);
        Assert.NotNull(await backup.RunIfDueAsync());

        Assert.Equal(2, backup.List().Count);
    }

    [Fact]
    public async Task KeepsOnlyTheNewestFive()
    {
        var backup = Create();
        for (var week = 0; week < 8; week++)
        {
            await backup.RunAsync();
            _time.Now = _time.Now.AddDays(7);
        }

        var kept = backup.List();
        Assert.Equal(AutoBackup.Keep, kept.Count);
        Assert.Equal(new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc), kept[0].CreatedAtUtc);
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
    }

    [Fact]
    public async Task TheFilesAreRealBackups()
    {
        var backup = Create();
        var file = await backup.RunAsync();

        await using var stream = File.OpenRead(file.Path);
        Assert.Equal("1.0.0", LibraryBackup.ReadManifest(stream).AppVersion);
        Assert.Equal(file.CreatedAtUtc, backup.LastBackupUtc);
    }
}
