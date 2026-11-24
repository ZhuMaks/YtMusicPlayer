namespace YtMusicPlayer.YouTube.Auth;

/// <summary>Opens a URL in the user's default browser (implemented per platform by the app).</summary>
/// <remarks>
/// Google forbids sign-in inside embedded web views: the system browser is where the user is
/// already signed in, and the app never sees their password.
/// </remarks>
public interface IExternalBrowser
{
    /// <summary>Opens <paramref name="uri"/> in the system browser.</summary>
    Task OpenAsync(Uri uri, CancellationToken cancellationToken = default);
}
