using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace YtMusicPlayer.Data.Tests;

/// <summary>Creates contexts over one open in-memory SQLite connection (shared by a test).</summary>
internal sealed class InMemoryContextFactory(SqliteConnection connection) : IDbContextFactory<LibraryDbContext>
{
    public LibraryDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<LibraryDbContext>().UseSqlite(connection).Options);
}
