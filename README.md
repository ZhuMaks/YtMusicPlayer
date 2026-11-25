# YtMusicPlayer

Cross-platform music player (Windows + Android) built with **.NET MAUI** that uses YouTube as its music library — in the spirit of YouTube Music / Spotify.

> Educational pet project. Not affiliated with Google or YouTube.

## Planned features

- Sign in with a Google account (OAuth 2.0) and import your YouTube playlists
- Music search (tracks, artists, keywords)
- Audio-only playback with background play (minimized window / locked phone screen)
- Play / pause, next / previous, shuffle, repeat, volume, progress bar
- Cover art with local caching
- Listening history and auto-generated mixes (Daily Mix, Discover Mix, Artist Radio, genre mixes)

## Architecture

```
src/
  YtMusicPlayer.Core     Domain layer: models, abstractions, playback logic (no UI, no I/O)
  YtMusicPlayer.YouTube  YouTube search and audio streams (YoutubeExplode) behind Core interfaces
  YtMusicPlayer          .NET MAUI app: Views (XAML) + ViewModels (MVVM), MediaElement player, platform code
tests/
  YtMusicPlayer.Core.Tests   xUnit tests for the domain layer
```

Key ideas:

- **MVVM** with [CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/) source generators
- **Dependency Injection** — everything is wired in `MauiProgram.cs` (composition root)
- **Dependency inversion** — the app depends on interfaces from `Core` (`ITrackSearchService`, `IAudioStreamResolver`, `IAudioPlayer`, ...), never on concrete libraries
- **Strategy** — `IAudioStreamResolver` implementations can be swapped when YouTube changes its streaming
- **Facade** — `PlayerService` hides the queue, the stream resolver and the audio player behind one API
- **Adapter** — `MediaElementAudioPlayer` turns the MediaElement control into the `IAudioPlayer` interface

## Requirements

- Visual Studio 2026 with the **.NET Multi-platform App UI** workload (Android SDK API 36 for the Android build)
- .NET 10 SDK

## Build & run

1. Open `YtMusicPlayer.sln`
2. Select **Windows Machine** (or an Android emulator) as the target
3. Press **F5**

Run tests: **Test → Run All Tests**.

## Google sign-in setup (optional)

Search and playback work without an account. To sign in, see your YouTube playlists and sync
your library between devices, create your own OAuth client (free); the app never ships anyone's
credentials:

1. In [Google Cloud Console](https://console.cloud.google.com) create a project and enable
   **YouTube Data API v3** and **Google Drive API** (*APIs & Services → Library*).
2. Open **Google Auth Platform** → *Get started*: app name, support e-mail, audience **External**.
3. *Audience → Test users*: add the Google account(s) you will sign in with.
4. *Data Access*: add the scopes `https://www.googleapis.com/auth/youtube.readonly` and
   `https://www.googleapis.com/auth/drive.appdata`.
5. *Clients → Create client* → type **Desktop app** → **Download JSON**.
6. Save the file as `src/YtMusicPlayer/google-client.local.json` and rebuild.

For **Android** create a second client in the same project:

7. *Clients → Create client* → type **Android**, package name `com.ytmusicplayer.app`, and the
   SHA-1 of your signing certificate. For debug builds that is the .NET Android debug keystore
   (`%LOCALAPPDATA%\Xamarin\Mono for Android\debug.keystore`, password `android`):
   `keytool -list -v -keystore "<path>" -storepass android`.
8. Open the client → *Advanced settings* → enable **Custom URI scheme** → *Save*.
9. Save the client id as `src/YtMusicPlayer/google-client.android.local.json`:
   `{ "android": { "client_id": "....apps.googleusercontent.com" } }` (Android clients have no secret).

The files are git-ignored (`*.local.json`) and embedded into the app at build time: Windows
builds take the Desktop client, Android builds the Android one.
While the Google Cloud app is in *Testing* status, Google ends the session after 7 days and
you sign in again.

How it works: OAuth 2.0 authorization code flow with PKCE. On Windows the Google page opens in
the system browser and the redirect comes to a loopback address
(`http://127.0.0.1:<random port>/`, RFC 8252); on Android it opens in a Chrome Custom Tab and
the redirect comes back through the custom URI scheme `com.ytmusicplayer.app:/oauth2redirect`.
Tokens are kept in the OS secure storage. The app requests read-only access to YouTube.

## Library sync

Everything except per-device preferences (volume, language) is shared by all devices signed in to
the same Google account: likes, own playlists, the whole listening history, search history, the
autoplay setting, and what each device was playing, so the home page offers *Continue from <device>*
at the position where the other device stopped. Each device works with its local SQLite database
(so the app works offline) and exchanges gzip-compressed JSON files in the app's hidden
[appDataFolder](https://developers.google.com/workspace/drive/api/guides/appdata) on Google Drive:
`library.json.gz` and one `history-yyyy-MM.json.gz` per month. Each device remembers the version of
every file and skips files that changed on neither side, so a normal sync transfers only what
changed. The `drive.appdata` permission only gives access to that folder, not to the user's files.

Merging is "last writer wins" per item: every like and playlist carries the time of its last
change, and deletions leave a *tombstone* with the time of deletion, so a deleted item is not
brought back by a device that still has it. Plays are only ever added, so histories are joined.
Sync runs at start, a few seconds after a change, every 5 minutes and when the app goes to or
comes back from the background; the status and a *Sync now* button are in Settings.

## License

[MIT](LICENSE)
