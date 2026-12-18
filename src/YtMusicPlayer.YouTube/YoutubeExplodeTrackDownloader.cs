using YoutubeExplode;
using YoutubeExplode.Videos.Streams;
using YtMusicPlayer.Core.Abstractions;
using YtMusicPlayer.Core.Downloads;
using YtMusicPlayer.Core.Models;

namespace YtMusicPlayer.YouTube;

/// <summary>Saves the same audio stream the player would play, plus the cover picture.</summary>
/// <remarks>
/// YoutubeExplode downloads in ranged chunks, which YouTube does not slow down the way it slows a
/// single long request. The file is written as ".part" and renamed when complete, so a cancelled or
/// broken download never looks like a finished one.
/// </remarks>
public sealed class YoutubeExplodeTrackDownloader(YoutubeClientProvider clients, HttpClient http) : ITrackDownloader
{
    public async Task<DownloadResult> DownloadAsync(Track track, string folder, IProgress<double>? progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(track);

        // The stream URLs belong to the visitor that got them, so a manifest and its download use
        // the same client, and a rejected visitor retries both with a new one.
        var audioPath = await clients.RunAsync(
            async client =>
            {
                var manifest = await client.Videos.Streams.GetManifestAsync(track.Id, cancellationToken).ConfigureAwait(false);
                var stream = manifest.GetAudioOnlyStreams().TryGetWithHighestBitrate()
                    ?? throw new InvalidOperationException($"Video '{track.Id}' has no audio-only streams.");

                var path = Path.Combine(folder, $"{track.Id}.{stream.Container.Name}");
                var partialPath = path + ".part";
                try
                {
                    await client.Videos.Streams.DownloadAsync(stream, partialPath, progress, cancellationToken).ConfigureAwait(false);
                    File.Move(partialPath, path, overwrite: true);
                }
                catch
                {
                    TryDelete(partialPath);
                    throw;
                }

                return path;
            },
            cancellationToken).ConfigureAwait(false);

        var cover = await TrySaveCoverAsync(track, folder, cancellationToken).ConfigureAwait(false);
        return new DownloadResult(audioPath, new FileInfo(audioPath).Length, cover);
    }

    // The cover is nice to have: without it the track still plays, the list just shows the web picture.
    private async Task<string?> TrySaveCoverAsync(Track track, string folder, CancellationToken cancellationToken)
    {
        if (track.ThumbnailUrl is not { } url || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.IsFile)
        {
            return null;
        }

        try
        {
            var bytes = await http.GetByteArrayAsync(uri, cancellationToken).ConfigureAwait(false);
            var path = Path.Combine(folder, $"{track.Id}.jpg");
            await File.WriteAllBytesAsync(path, bytes, cancellationToken).ConfigureAwait(false);
            return path;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Left behind; overwritten by the next attempt.
        }
    }
}
