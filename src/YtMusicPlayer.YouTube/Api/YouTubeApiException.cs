using System.Net;

namespace YtMusicPlayer.YouTube.Api;

/// <summary>The YouTube Data API returned an error (quota exceeded, API disabled, ...).</summary>
public sealed class YouTubeApiException : Exception
{
    public YouTubeApiException()
    {
    }

    public YouTubeApiException(string message)
        : base(message)
    {
    }

    public YouTubeApiException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public YouTubeApiException(HttpStatusCode statusCode, string? reason, string message)
        : base(message)
    {
        StatusCode = statusCode;
        Reason = reason;
    }

    /// <summary>HTTP status of the failed request.</summary>
    public HttpStatusCode? StatusCode { get; }

    /// <summary>Google's error reason, e.g. "quotaExceeded" or "accessNotConfigured".</summary>
    public string? Reason { get; }
}
