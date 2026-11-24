using System.Text.Json.Serialization;

namespace YtMusicPlayer.YouTube.Auth;

// DTOs (data transfer objects) mirror Google's JSON exactly; they never leave this project.
// The OAuth endpoints use snake_case names, hence the explicit JsonPropertyName attributes.

/// <summary>Response of https://oauth2.googleapis.com/token.</summary>
internal sealed record TokenResponse(
    [property: JsonPropertyName("access_token")] string? AccessToken,
    [property: JsonPropertyName("refresh_token")] string? RefreshToken,
    [property: JsonPropertyName("expires_in")] int ExpiresIn,
    [property: JsonPropertyName("error")] string? Error,
    [property: JsonPropertyName("error_description")] string? ErrorDescription);

/// <summary>Response of the OpenID Connect userinfo endpoint.</summary>
internal sealed record UserInfoResponse(string? Sub, string? Name, string? Email, string? Picture);
