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
    private static readonly Uri s_filesEndpoint = new("https://www.googleapis.com/drive/v3/files");
    private static readonly Uri s_uploadEndpoint = new("https://www.googleapis.com/upload/drive/v3/files");

    private readonly HttpClient _http;
    private readonly IAuthService _auth;

    // Drive addresses files by id, the app by name: the ids from the last listing.
    private Dictionary<string, string> _fileIds = new(StringComparer.Ordinal);

    public GoogleDriveLibraryStore(HttpClient http, IAuthService auth)
    {
        _http = http;
        _auth = auth;
    }

    public async Task<IReadOnlyList<RemoteFileInfo>> ListAsync(CancellationToken cancellationToken = default)
    {
        var files = new Dictionary<string, (string Id, long Version)>(StringComparer.Ordinal);
        string? pageToken = null;
        do
        {
            // Oldest first: if two devices ever created the same file at the same moment, all of them use the same one.
            var query = "?spaces=appDataFolder&fields=nextPageToken,files(id,name,version)&orderBy=createdTime&pageSize=1000"
                + (pageToken is null ? string.Empty : "&pageToken=" + Uri.EscapeDataString(pageToken));

            using var request = await CreateRequestAsync(HttpMethod.Get, new Uri(s_filesEndpoint + query), cancellationToken).ConfigureAwait(false);
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

            var page = await response.Content.ReadFromJsonAsync(GoogleJsonContext.Default.DriveFileList, cancellationToken).ConfigureAwait(false);
            foreach (var file in page?.Files ?? [])
            {
                if (!string.IsNullOrEmpty(file.Id) && !string.IsNullOrEmpty(file.Name))
                {
                    files.TryAdd(file.Name, (file.Id, ParseVersion(file.Version)));
                }
            }

            pageToken = page?.NextPageToken;
        }
        while (pageToken is not null);

        _fileIds = files.ToDictionary(f => f.Key, f => f.Value.Id, StringComparer.Ordinal);
        return files.Select(f => new RemoteFileInfo(f.Key, f.Value.Version)).ToList();
    }

    public async Task<byte[]?> DownloadAsync(string name, CancellationToken cancellationToken = default)
    {
        var fileId = await FindIdAsync(name, cancellationToken).ConfigureAwait(false);
        if (fileId is null)
        {
            return null;
        }

        using var request = await CreateRequestAsync(HttpMethod.Get, FileUri(s_filesEndpoint, fileId, "alt=media"), cancellationToken).ConfigureAwait(false);
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            // Deleted since the listing.
            _fileIds.Remove(name);
            return null;
        }

        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
        return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<long> UploadAsync(string name, byte[] content, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(content);

        var fileId = await FindIdAsync(name, cancellationToken).ConfigureAwait(false);
        if (fileId is not null)
        {
            // Simple upload: replaces the content of the existing file.
            using var request = await CreateRequestAsync(HttpMethod.Patch, FileUri(s_uploadEndpoint, fileId, "uploadType=media&fields=version"), cancellationToken).ConfigureAwait(false);
            request.Content = GzipContent(content);
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.NotFound)
            {
                await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
                return await ReadVersionAsync(response, cancellationToken).ConfigureAwait(false);
            }

            // Deleted in the meantime: create it again below.
            _fileIds.Remove(name);
        }

        return await CreateFileAsync(name, content, cancellationToken).ConfigureAwait(false);
    }

    private async Task<long> CreateFileAsync(string name, byte[] content, CancellationToken cancellationToken)
    {
        var metadata = JsonSerializer.Serialize(new DriveFileMetadata(name, ["appDataFolder"]), GoogleJsonContext.Default.DriveFileMetadata);

        // Multipart upload: metadata (name, folder) and content in one request.
        using var request = await CreateRequestAsync(HttpMethod.Post, new Uri(s_uploadEndpoint + "?uploadType=multipart&fields=id,version"), cancellationToken).ConfigureAwait(false);
        request.Content = new MultipartContent("related")
        {
            new StringContent(metadata, Encoding.UTF8, "application/json"),
            GzipContent(content),
        };

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        var file = await response.Content.ReadFromJsonAsync(GoogleJsonContext.Default.DriveFile, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(file?.Id))
        {
            throw new LibrarySyncException(LibrarySyncError.Other, "Google Drive did not return the id of the new file.");
        }

        _fileIds[name] = file.Id;
        return ParseVersion(file.Version);
    }

    // The id from the last listing; lists again if the file is not known yet.
    private async Task<string?> FindIdAsync(string name, CancellationToken cancellationToken)
    {
        if (!_fileIds.ContainsKey(name))
        {
            await ListAsync(cancellationToken).ConfigureAwait(false);
        }

        return _fileIds.GetValueOrDefault(name);
    }

    private static async Task<long> ReadVersionAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var file = await response.Content.ReadFromJsonAsync(GoogleJsonContext.Default.DriveFile, cancellationToken).ConfigureAwait(false);
        return ParseVersion(file?.Version);
    }

    private static long ParseVersion(string? version) =>
        long.TryParse(version, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : 0;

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
