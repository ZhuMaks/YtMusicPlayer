using System.Net;
using System.Text;

namespace YtMusicPlayer.YouTube.Tests.Fakes;

/// <summary>
/// Replaces the network: HttpClient sends every request here and gets a prepared response.
/// Records the requests so tests can check what was sent.
/// </summary>
internal sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, string, (HttpStatusCode Status, string Json)> _respond;

    public FakeHttpHandler(Func<HttpRequestMessage, string, (HttpStatusCode Status, string Json)> respond)
    {
        _respond = respond;
    }

    public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request, body));

        var (status, json) = _respond(request, body);
        return new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }
}
