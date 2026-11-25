using Android.App;
using Android.Content;
using Android.Content.PM;

namespace YtMusicPlayer;

/// <summary>
/// Receives the Google sign-in redirect (<c>com.ytmusicplayer.app:/oauth2redirect?code=...</c>):
/// the intent filter tells Android that this app opens such addresses. The base class passes the
/// address to <see cref="WebAuthenticator"/>, which completes the waiting sign-in.
/// </summary>
[Activity(NoHistory = true, LaunchMode = LaunchMode.SingleTop, Exported = true)]
[IntentFilter(
    new[] { Intent.ActionView },
    Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable },
    DataScheme = WebAuthenticatorBroker.CallbackScheme,
    DataPath = WebAuthenticatorBroker.CallbackPath)]
public class WebAuthenticationCallbackActivity : WebAuthenticatorCallbackActivity
{
}
