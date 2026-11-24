using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace YtMusicPlayer.YouTube.Auth;

/// <summary>
/// Receives the OAuth redirect on http://127.0.0.1:{port}/ ("loopback redirect", RFC 8252).
/// After sign-in Google sends the browser to this address with ?code=...&amp;state=..., and this
/// tiny one-request HTTP server reads them.
/// </summary>
/// <remarks>
/// Built on <see cref="TcpListener"/> instead of HttpListener: it needs no admin rights or URL
/// reservations on Windows and behaves the same on every platform.
/// </remarks>
public sealed class LoopbackRedirectListener : IDisposable
{
    private const int MaxRequestBytes = 16 * 1024;

    // Browsers sometimes open "speculative" connections and send nothing; don't wait on them forever.
    private static readonly TimeSpan s_requestReadTimeout = TimeSpan.FromSeconds(5);

    private const string ResponseHtml = """
        <!DOCTYPE html>
        <html lang="uk"><head><meta charset="utf-8"><title>YtMusicPlayer</title>
        <style>body{background:#121212;color:#fff;font-family:Segoe UI,sans-serif;text-align:center;padding-top:15vh}</style>
        </head><body>
        <h1>YtMusicPlayer</h1>
        <p>Можете закрити цю вкладку й повернутися до застосунку.</p>
        <p>You can close this tab and return to the app.</p>
        </body></html>
        """;

    private readonly TcpListener _listener;

    public LoopbackRedirectListener()
    {
        // Port 0 = the OS picks a free port. Listening on loopback only: other machines can't connect.
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();

        var port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        RedirectUri = new Uri($"http://127.0.0.1:{port.ToString(CultureInfo.InvariantCulture)}/");
    }

    /// <summary>The redirect_uri to send to Google.</summary>
    public Uri RedirectUri { get; }

    /// <summary>Waits for the browser redirect and returns its query parameters.</summary>
    public async Task<IReadOnlyDictionary<string, string>> WaitForCallbackAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            using var client = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
            var stream = client.GetStream();

            var requestLine = await ReadRequestLineAsync(stream, cancellationToken).ConfigureAwait(false);
            if (requestLine is null)
            {
                continue;
            }

            // Request line: "GET /?code=...&state=... HTTP/1.1".
            var parts = requestLine.Split(' ');
            var query = parts.Length >= 2 ? ParseQuery(parts[1]) : new Dictionary<string, string>();

            if (query.ContainsKey("code") || query.ContainsKey("error"))
            {
                await WriteResponseAsync(stream, "200 OK", ResponseHtml, cancellationToken).ConfigureAwait(false);
                return query;
            }

            // Anything else (e.g. /favicon.ico) is not the redirect.
            await WriteResponseAsync(stream, "404 Not Found", string.Empty, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Parses the query string of a request target such as "/?code=a%2Fb&amp;state=x".</summary>
    public static IReadOnlyDictionary<string, string> ParseQuery(string requestTarget)
    {
        ArgumentNullException.ThrowIfNull(requestTarget);

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var questionMark = requestTarget.IndexOf('?', StringComparison.Ordinal);
        if (questionMark < 0)
        {
            return result;
        }

        foreach (var pair in requestTarget[(questionMark + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=', StringComparison.Ordinal);
            var key = equals < 0 ? pair : pair[..equals];
            var value = equals < 0 ? string.Empty : pair[(equals + 1)..];
            result[Decode(key)] = Decode(value);
        }

        return result;
    }

    public void Dispose() => _listener.Dispose();

    // In query strings "+" means a space; UnescapeDataString decodes the %XX sequences.
    private static string Decode(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));

    private static async Task<string?> ReadRequestLineAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_requestReadTimeout);

        var buffer = new byte[MaxRequestBytes];
        var length = 0;
        try
        {
            // Read until the end of the HTTP headers (an empty line).
            while (length < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(length), timeout.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                length += read;
                if (Encoding.ASCII.GetString(buffer, 0, length).Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        if (length == 0)
        {
            return null;
        }

        var text = Encoding.ASCII.GetString(buffer, 0, length);
        var lineEnd = text.IndexOf("\r\n", StringComparison.Ordinal);
        return lineEnd < 0 ? text : text[..lineEnd];
    }

    private static async Task WriteResponseAsync(NetworkStream stream, string status, string html, CancellationToken cancellationToken)
    {
        var body = Encoding.UTF8.GetBytes(html);
        var header = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\n"
            + $"Content-Length: {body.Length.ToString(CultureInfo.InvariantCulture)}\r\nConnection: close\r\n\r\n");

        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(body, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
