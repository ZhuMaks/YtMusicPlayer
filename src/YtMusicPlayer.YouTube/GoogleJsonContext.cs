using System.Text.Json.Serialization;
using YtMusicPlayer.YouTube.Api;
using YtMusicPlayer.YouTube.Auth;
using YtMusicPlayer.YouTube.Takeout;

namespace YtMusicPlayer.YouTube;

/// <summary>
/// System.Text.Json source generator: the (de)serialization code for these types is generated at
/// build time instead of using reflection at run time. Faster startup and safe with trimming
/// (Android release builds remove code that looks unused, which breaks reflection).
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(OAuthTokens))]
[JsonSerializable(typeof(TokenResponse))]
[JsonSerializable(typeof(UserInfoResponse))]
[JsonSerializable(typeof(GoogleErrorResponse))]
[JsonSerializable(typeof(PlaylistListResponse))]
[JsonSerializable(typeof(PlaylistItemListResponse))]
[JsonSerializable(typeof(VideoListResponse))]
[JsonSerializable(typeof(TakeoutEntry))]
internal sealed partial class GoogleJsonContext : JsonSerializerContext
{
}
