using System.Net;
using System.Text;
using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.YouTube.Drive;
using YtMusicPlayer.YouTube.Tests.Fakes;

namespace YtMusicPlayer.YouTube.Tests;

public sealed class GoogleDriveLibraryStoreTests : IDisposable
{
    private FakeHttpHandler _handler = new((_, _) => (HttpStatusCode.OK, "{}"));
    private HttpClient? _http;

    public void Dispose()
    {
        _http?.Dispose();
        _handler.Dispose();
    }

    [Fact]
    public async Task Download_WithoutFile_ReturnsNull_AndSearchesTheAppFolder()
    {
        var store = CreateStore((_, _) => (HttpStatusCode.OK, """{"files":[]}"""));

        Assert.Null(await store.DownloadAsync());

        var query = Uri.UnescapeDataString(_handler.Requests[0].Request.RequestUri!.Query);
        Assert.Contains("spaces=appDataFolder", query, StringComparison.Ordinal);
        Assert.Contains($"name = '{GoogleDriveLibraryStore.FileName}'", query, StringComparison.Ordinal);
        Assert.Equal(FakeAuthService.Token, _handler.Requests[0].Request.Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task Download_ReturnsTheFileContent()
    {
        var store = CreateStore((request, _) => request.RequestUri!.AbsolutePath.EndsWith("/F1", StringComparison.Ordinal)
            ? (HttpStatusCode.OK, "content")
            : (HttpStatusCode.OK, """{"files":[{"id":"F1"}]}"""));

        var bytes = await store.DownloadAsync();

        Assert.Equal("content", Encoding.UTF8.GetString(bytes!));
        Assert.Contains("alt=media", _handler.Requests[1].Request.RequestUri!.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Upload_CreatesTheFileOnce_ThenReplacesItsContent()
    {
        var store = CreateStore((request, _) => request.Method == HttpMethod.Get
            ? (HttpStatusCode.OK, """{"files":[]}""")
            : (HttpStatusCode.OK, """{"id":"F1"}"""));

        await store.UploadAsync([1, 2, 3]);
        await store.UploadAsync([4, 5, 6]);

        var create = _handler.Requests[1];
        Assert.Equal(HttpMethod.Post, create.Request.Method);
        Assert.Equal("/upload/drive/v3/files", create.Request.RequestUri!.AbsolutePath);
        Assert.Equal("multipart/related", create.Request.Content!.Headers.ContentType!.MediaType);
        Assert.Contains("appDataFolder", create.Body, StringComparison.Ordinal);
        Assert.Contains(GoogleDriveLibraryStore.FileName, create.Body, StringComparison.Ordinal);

        // The second upload reuses the id: no second search, no second file.
        var update = _handler.Requests[2];
        Assert.Equal(3, _handler.Requests.Count);
        Assert.Equal(HttpMethod.Patch, update.Request.Method);
        Assert.Equal("/upload/drive/v3/files/F1", update.Request.RequestUri!.AbsolutePath);
    }

    [Theory]
    [InlineData("insufficientPermissions", LibrarySyncError.PermissionMissing)]
    [InlineData("accessNotConfigured", LibrarySyncError.ServiceDisabled)]
    public async Task GoogleErrors_BecomeSyncErrorsTheUiCanExplain(string reason, LibrarySyncError expected)
    {
        var store = CreateStore((_, _) => (HttpStatusCode.Forbidden,
            $$$"""{"error":{"code":403,"message":"Denied","errors":[{"reason":"{{{reason}}}"}]}}"""));

        var ex = await Assert.ThrowsAsync<LibrarySyncException>(() => store.DownloadAsync());

        Assert.Equal(expected, ex.Error);
    }

    private GoogleDriveLibraryStore CreateStore(Func<HttpRequestMessage, string, (HttpStatusCode, string)> respond)
    {
        _handler.Dispose();
        _handler = new FakeHttpHandler(respond);
        _http = new HttpClient(_handler, disposeHandler: false);
        return new GoogleDriveLibraryStore(_http, new FakeAuthService());
    }
}
