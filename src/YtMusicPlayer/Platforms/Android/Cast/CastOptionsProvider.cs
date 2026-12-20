using Android.Content;
using Android.Gms.Cast;
using Android.Gms.Cast.Framework;
using Android.Runtime;

namespace YtMusicPlayer.Cast;

/// <summary>
/// Tells Google Cast which receiver to start: the Default Media Receiver, a player built into
/// every Chromecast and Android TV, so no receiver app of our own is needed. Named in
/// AndroidManifest.xml (OPTIONS_PROVIDER_CLASS_NAME), hence the fixed Java name.
/// </summary>
[Register("com/ytmusicplayer/cast/CastOptionsProvider")]
public sealed class CastOptionsProvider : Java.Lang.Object, IOptionsProvider
{
    public CastOptions GetCastOptions(Context context) =>
        new CastOptions.Builder()
            .SetReceiverApplicationId(CastMediaControlIntent.DefaultMediaReceiverApplicationId)
            // Android's own output switcher (e.g. on a Pixel) can move the music to the TV and back.
            .SetRemoteToLocalEnabled(true)
            .SetStopReceiverApplicationWhenEndingSession(true)
            .Build();

    public IList<SessionProvider>? GetAdditionalSessionProviders(Context context) => null;
}
