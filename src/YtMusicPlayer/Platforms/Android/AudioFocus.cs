using Android.Runtime;
using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer;

namespace YtMusicPlayer;

/// <summary>Makes the toolkit's ExoPlayer a well-behaved music player on Android.</summary>
/// <remarks>
/// Android lets one app at a time hold the "audio focus". With focus handling on, ExoPlayer pauses
/// when another app starts playing (SoundCloud, a video), pauses for a phone call and continues
/// after it, and turns itself down for a short sound such as a navigation prompt.
/// "Becoming noisy" is the headphones being unplugged: the music pauses instead of going on
/// through the speaker. The toolkit sets neither, so they are set here on its player.
/// </remarks>
internal static class AudioFocus
{
    // C.USAGE_MEDIA and C.AUDIO_CONTENT_TYPE_MUSIC in Media3.
    private const int UsageMedia = 1;
    private const int ContentTypeMusic = 2;

    public static void Enable(IPlayer player)
    {
        try
        {
            // JavaCast asks Java whether the object really is an ExoPlayer (a plain C# cast cannot).
            var exoPlayer = player.JavaCast<IExoPlayer>();
            var attributes = new AudioAttributes.Builder()
                .SetUsage(UsageMedia)!
                .SetContentType(ContentTypeMusic)!
                .Build()!;

            exoPlayer.SetAudioAttributes(attributes, true);
            exoPlayer.SetHandleAudioBecomingNoisy(true);
        }
        catch (Exception ex) when (ex is InvalidCastException or Java.Lang.Exception)
        {
            // Not an ExoPlayer after a toolkit update: playback still works, only without focus handling.
            System.Diagnostics.Debug.WriteLine($"[Player] Audio focus not enabled: {ex.Message}");
        }
    }
}
