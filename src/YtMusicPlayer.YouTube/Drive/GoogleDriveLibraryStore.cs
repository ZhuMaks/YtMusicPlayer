using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Sync;
using YtMusicPlayer.YouTube.Api;

namespace YtMusicPlayer.YouTube.Drive;

/// <summary>
/// Keeps the synced library as one file in the app data folder of the user's Google Drive.
/// </summary>
/// <remarks>
/// <para>appDataFolder is a hidden folder that belongs to this app: the user doesn't see it among
/// their files, and with the drive.appdata permission the app can't see any of the user's own files.
/// The file is small (a few hundred KB) and counts toward the user's Drive storage.</para>
/// <para>Every device signed in to the same Google account reads and writes the same file, which is
/// what makes "sign in on the phone and your library is there" work.</para>
/// </remarks>
public sealed class GoogleDriveLibraryStore : IRemoteLibraryStore
{
    public const string FileName = "library.json.gz";

    private static readonly Uri s_filesEndpoint = new("https://www.googleapis.com/drive/v3/files");
    private static readonly Uri s_uploadEndpoint = new("https://www.googleapis.com/upload/drive/v3/files");

    private readonly HttpClient _http;
    private readonly IAuthService _auth;

    // The file's id does not change, so it is looked up once (until the file disappears).
    private string? _fileId;

    public GoogleDriveLibraryStore(HttpClient http, IAuthService auth)
    {
        _http = http;
        _auth = auth;
    }

    public async Task<byte[]?> DownloadAsync(CancellationToken cancellationToken = default)
    {
        // Two attempts: a remembered id may belong to a file that was deleted and created again.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var fileId = _fileId ?? await FindFileAsync(cancellationToken).ConfigureAwait(false);
            if (fileId is null)
            {
                return null;
            }

            using var request = await CreateRequestAsync(HttpMethod.Get, FileUri(s_filesEndpoint, fileId, "alt=media"), cancellationToken).ConfigureAwait(false);
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _fileId = null;
                continue;
            }

            await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
            _fileId = fileId;
            return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    public async Task UploadAsync(byte[] content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        var fileId = _fileId ?? await FindFileAsync(cancellationToken).ConfigureAwait(false);
        if (fileId is not null)
        {
            // Simple upload: replaces the content of the existing file.
            using var request = await CreateRequestAsync(HttpMethod.Patch, FileUri(s_uploadEndpoint, fileId, "uploadType=media"), cancellationToken).ConfigureAwait(false);
            request.Content = GzipContent(content);
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.NotFound)
            {
                await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
                _fileId = fileId;
                return;
            }

            // Deleted in the meantime: create it again below.
        }

        _fileId = await CreateFileAsync(content, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> CreateFileAsync(byte[] content, CancellationToken cancellationToken)
    {
        var metadata = JsonSerializer.Serialize(new DriveFileMetadata(FileName, ["appDataFolder"]), GoogleJsonContext.Default.DriveFileMetadata);

        // Multipart upload: metadata (name, folder) and content in one request.
        using var request = await CreateRequestAsync(HttpMethod.Post, new Uri(s_uploadEndpoint + "?uploadType=multipart&fields=id"), cancellationToken).ConfigureAwait(false);
        request.Content = new MultipartContent("related")
        {
            new StringContent(metadata, Encoding.UTF8, "application/json"),
            GzipContent(content),
        };

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        var file = await response.Content.ReadFromJsonAsync(GoogleJsonContext.Default.DriveFile, cancellationToken).ConfigureAwait(false);
        return file?.Id ?? throw new LibrarySyncException(LibrarySyncError.Other, "Google Drive did not return the id of the new file.");
    }

    private async Task<string?> FindFileAsync(CancellationToken cancellationToken)
    {
        // Oldest first: if two devices ever created the file at the same moment, all of them use the same one.
        var query = Uri.EscapeDataString($"name = '{FileName}'");
        var uri = new Uri(s_filesEndpoint + $"?spaces=appDataFolder&q={query}&fields=files(id)&orderBy=createdTime");

        using var request = await CreateRequestAsync(HttpMethod.Get, uri, cancellationToken).ConfigureAwait(false);
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        var list = await response.Content.ReadFromJsonAsync(GoogleJsonContext.Default.DriveFileList, cancellationToken).ConfigureAwait(false);
        return list?.Files?.Select(f => f.Id).FirstOrDefault(id => !string.IsNullOrEmpty(id));
    }

    private static Uri FileUri(Uri endpoint, string fileId, string query) =>
        new($"{endpoint}/{Uri.EscapeDataString(fileId)}?{query}");

    private static ByteArrayContent GzipContent(byte[] content)
    {
        var body = new ByteArrayContent(content);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/gzip");
        return body;
    }

    private async Task<HttpRequestMessage> CreateRequestAsync(HttpMethod method, Uri uri, CancellationToken cancellationToken)
    {
        var accessToken = await _auth.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
        var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

    // Turns Google's error into a reason the UI can explain.
    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        GoogleError? error = null;
        try
        {
            error = (await response.Content.ReadFromJsonAsync(GoogleJsonContext.Default.GoogleErrorResponse, cancellationToken).ConfigureAwait(false))?.Error;
        }
        catch (JsonException)
        {
            // Not a JSON error body (e.g. a proxy page); the status code below is all there is.
        }

        var reason = error?.Errors is [var first, ..] ? first.Reason : null;
        var message = error?.Message ?? $"Google Drive request failed ({(int)response.StatusCode}).";
        var kind = reason switch
        {
            // Signed in before the app asked for Drive access, or the box was unticked on the consent page.
            "insufficientPermissions" => LibrarySyncError.PermissionMissing,
            "accessNotConfigured" => LibrarySyncError.ServiceDisabled,
            _ when message.Contains("insufficient authentication scopes", StringComparison.OrdinalIgnoreCase) => LibrarySyncError.PermissionMissing,
            _ when message.Contains("has not been used in project", StringComparison.OrdinalIgnoreCase) => LibrarySyncError.ServiceDisabled,
            _ when (int)response.StatusCode >= 500 => LibrarySyncError.Network, // Google's side; try again later
            _ => LibrarySyncError.Other,
        };

        throw new LibrarySyncException(kind, message);
    }
}
