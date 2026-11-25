namespace YtMusicPlayer.Data.Entities;

/// <summary>A recent search query.</summary>
public sealed class SearchHistoryEntity
{
    /// <summary>The query in upper case: one row per query whatever its letter case.</summary>
    public required string Key { get; set; }

    /// <summary>The query as last typed.</summary>
    public required string Query { get; set; }

    public DateTime SearchedAtUtc { get; set; }
}
