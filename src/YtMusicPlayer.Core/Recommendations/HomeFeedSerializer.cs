using System.Text.Json;
using System.Text.Json.Serialization;

namespace YtMusicPlayer.Core.Recommendations;

/// <summary>Saves the built home feed as JSON, so the page shows it instantly on the next start.</summary>
public static class HomeFeedSerializer
{
    public static string ToJson(HomeFeedSnapshot snapshot) =>
        JsonSerializer.Serialize(snapshot, HomeFeedJsonContext.Default.HomeFeedSnapshot);

    /// <summary>The saved feed, or null if the text is not a valid one (e.g. from an older version).</summary>
    public static HomeFeedSnapshot? FromJson(string json)
    {
        try
        {
            var snapshot = JsonSerializer.Deserialize(json, HomeFeedJsonContext.Default.HomeFeedSnapshot);

            // Missing fields arrive as null (see LibrarySnapshotSerializer): treat such a file as unusable.
            return snapshot?.Sections is null || snapshot.Sections.Any(s => s?.Playlists is null) ? null : snapshot;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(HomeFeedSnapshot))]
internal sealed partial class HomeFeedJsonContext : JsonSerializerContext
{
}
