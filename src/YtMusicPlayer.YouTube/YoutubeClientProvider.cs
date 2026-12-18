using System.Net;
using YoutubeExplode;
using YoutubeExplode.Exceptions;

namespace YtMusicPlayer.YouTube;

/// <summary>
/// The YoutubeClient used for audio streams, replaced by a fresh one when YouTube rejects it.
/// </summary>
/// <remarks>
/// YouTube now and then rejects the anonymous "visitor" a client got on its first request: every
/// stream URL then answers 403 Forbidden (or the player asks to "sign in to confirm you're not a
/// bot"), for every video, until the app restarts. YoutubeExplode keeps the visitor for the
/// client's lifetime and its own retries reuse it (Tyrrrz/YoutubeExplode#987). A new client on a
/// handler without a shared cookie jar gets a new visitor, which usually works at once.
/// </remarks>
public sealed class YoutubeClientProvider(Func<YoutubeClient> create)
{
    /// <summary>How many visitors one call tries before giving up.</summary>
    public const int MaxVisitors = 3;

    private YoutubeClient _current = create();

    /// <summary>A client for one stream request.</summary>
    public YoutubeClient Current => Volatile.Read(ref _current);

    /// <summary>Default clients: managed handler, no cookie jar (see remarks).</summary>
    public static YoutubeClient CreateDefault() => new(new HttpClient(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(15),
        UseCookies = false,
    }));

    /// <summary>
    /// Runs <paramref name="action"/>; when YouTube rejects the visitor, swaps the client and
    /// tries again, up to <see cref="MaxVisitors"/> visitors in all.
    /// </summary>
    public async Task<T> RunAsync<T>(Func<YoutubeClient, Task<T>> action, CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var client = Current;
            try
            {
                return await action(client).ConfigureAwait(false);
            }
            catch (Exception ex) when (attempt < MaxVisitors && IsVisitorRejection(ex) && !cancellationToken.IsCancellationRequested)
            {
                Renew(client);
            }
        }
    }

    /// <summary>Replaces <paramref name="rejected"/>, unless another call has already done so.</summary>
    public void Renew(YoutubeClient rejected) =>
        // The old client is not disposed: a call that started with it may still be running.
        Interlocked.CompareExchange(ref _current, create(), rejected);

    /// <summary>True for the errors of a rejected visitor (not for a deleted or private video).</summary>
    public static bool IsVisitorRejection(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.Forbidden } => true,
        VideoUnplayableException e => e.Message.Contains("not a bot", StringComparison.OrdinalIgnoreCase)
            || e.Message.Contains("sign in", StringComparison.OrdinalIgnoreCase),
        _ => false,
    };
}
