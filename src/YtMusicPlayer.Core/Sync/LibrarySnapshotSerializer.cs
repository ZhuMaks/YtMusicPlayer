using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace YtMusicPlayer.Core.Sync;

/// <summary>Turns a <see cref="LibrarySnapshot"/> into the cloud file (gzip-compressed JSON) and back.</summary>
/// <remarks>
/// JSON with repeated property names compresses very well: gzip makes the file several times smaller,
/// which matters on a phone with mobile data.
/// </remarks>
public static class LibrarySnapshotSerializer
{
    public static string ToJson(LibrarySnapshot snapshot) =>
        JsonSerializer.Serialize(snapshot, SyncJsonContext.Default.LibrarySnapshot);

    /// <exception cref="JsonException">The text is not a valid snapshot.</exception>
    /// <exception cref="LibrarySyncException">The snapshot comes from a newer app version.</exception>
    public static LibrarySnapshot FromJson(string json)
    {
        var snapshot = JsonSerializer.Deserialize(json, SyncJsonContext.Default.LibrarySnapshot)
            ?? throw new JsonException("The library file is empty.");

        if (snapshot.FormatVersion > LibrarySnapshot.CurrentFormatVersion)
        {
            throw new LibrarySyncException(
                LibrarySyncError.UnsupportedFormat,
                $"The library was synced by a newer version of the app (format {snapshot.FormatVersion}).");
        }

        // A file from an older app version lacks the newer lists. The source-generated code sets an
        // init-only property it finds no value for to null, replacing the "= []" default, so the
        // missing lists are filled in here. (Null-coalescing on "non-nullable" properties is on purpose.)
        return snapshot with
        {
            Tracks = snapshot.Tracks ?? [],
            Likes = snapshot.Likes ?? [],
            Playlists = snapshot.Playlists ?? [],
            History = snapshot.History ?? [],
            Tombstones = snapshot.Tombstones ?? [],
            SearchHistory = snapshot.SearchHistory ?? [],
            Settings = snapshot.Settings ?? [],
            Sessions = snapshot.Sessions ?? [],
        };
    }

    public static string ToJson(HistoryMonthSnapshot month) =>
        JsonSerializer.Serialize(month, SyncJsonContext.Default.HistoryMonthSnapshot);

    /// <exception cref="JsonException">The text is not a valid month file.</exception>
    /// <exception cref="LibrarySyncException">The file comes from a newer app version.</exception>
    public static HistoryMonthSnapshot HistoryFromJson(string json)
    {
        var month = JsonSerializer.Deserialize(json, SyncJsonContext.Default.HistoryMonthSnapshot)
            ?? throw new JsonException("The history file is empty.");

        if (month.FormatVersion > HistoryMonthSnapshot.CurrentFormatVersion)
        {
            throw new LibrarySyncException(
                LibrarySyncError.UnsupportedFormat,
                $"The history was synced by a newer version of the app (format {month.FormatVersion}).");
        }

        // Same as above: fields missing in the file arrive as null.
        return month with
        {
            Month = month.Month ?? string.Empty,
            Tracks = month.Tracks ?? [],
            Plays = month.Plays ?? [],
        };
    }

    /// <summary>Short text that changes whenever the JSON changes (SHA-256).</summary>
    public static string Fingerprint(string json) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));

    public static byte[] Compress(string json)
    {
        using var output = new MemoryStream();

        // The gzip stream must be closed (written to the end) before the bytes are read.
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(json));
        }

        return output.ToArray();
    }

    /// <exception cref="InvalidDataException">The data is not gzip.</exception>
    public static string Decompress(byte[] data)
    {
        using var input = new MemoryStream(data);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

/// <summary>Source-generated JSON code for the snapshot (no reflection, safe for trimmed Android builds).</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(LibrarySnapshot))]
[JsonSerializable(typeof(HistoryMonthSnapshot))]
internal sealed partial class SyncJsonContext : JsonSerializerContext
{
}
