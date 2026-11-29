# YtMusicPlayer

[![CI](https://github.com/ZhuMaks/YtMusicPlayer/actions/workflows/ci.yml/badge.svg)](https://github.com/ZhuMaks/YtMusicPlayer/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/ZhuMaks/YtMusicPlayer)](https://github.com/ZhuMaks/YtMusicPlayer/releases/latest)

A music player for **Windows and Android** built with **.NET MAUI**, using YouTube as its music
library, in the spirit of YouTube Music / Spotify. I built it for myself, to work exactly the way I
want, and use it every day on my PC and phone.

> Personal, non-commercial project. Not affiliated with, endorsed by or connected to Google or YouTube.

<!-- Screenshots: docs/screenshots/*.png -->

## Features

**Listening**
- Search tracks, artists and playlists (also by voice), with search history
- Audio-only playback that keeps going in the background: minimized window, locked phone screen,
  system media controls and the lock-screen player
- Queue with drag-and-drop reordering, shuffle, repeat, autoplay that continues with similar music
- Volume levelling between tracks, skipping of non-music videos (interviews, trailers), sleep timer
- Synced lyrics

**Library and recommendations**
- Likes, own playlists, listening history, artist pages
- Import of your YouTube playlists (Google sign-in)
- Home page built from your own listening: personal mixes, artist radio, discoveries, charts
- Downloads for offline listening, plus a "smart cache" that keeps your most-played tracks offline
  within a size limit

**Across devices and over the years**
- Library sync between all devices through your own Google Drive: likes, playlists, the whole
  history, settings, and *Continue from &lt;device&gt;* at the exact position
- Backups: save everything to one file and restore it, plus an automatic weekly copy
- Built-in update check against this repository's releases

**Comfort**
- Ukrainian and English interface
- Windows: sidebar layout, keyboard shortcuts (Space, ←/→, Ctrl+F, ...), mouse-wheel scrolling of shelves
- Diagnostics in Settings: recorded interface freezes and crash reports that can be shared

## Install

Download the latest version from [Releases](https://github.com/ZhuMaks/YtMusicPlayer/releases/latest).

- **Android**: `YtMusicPlayer-<version>.apk`. Open it on the phone and allow installing apps from
  this source when asked.
- **Windows 10/11 (x64)**: `YtMusicPlayer-<version>-Setup.exe`. Installs for the current user, no
  administrator rights needed. The installer is not code-signed, so Windows SmartScreen may warn:
  *More info → Run anyway*. A portable `...-win-x64.zip` is there too.

The app checks for a new release once a day and offers to download it. Updating keeps all your data.

Google sign-in (YouTube playlists, sync) needs your own Google Cloud OAuth client, see
[Google sign-in setup](#google-sign-in-setup-optional). Search, playback and everything else work
without an account.

## Architecture

```
src/
  YtMusicPlayer.Core      Domain: models, interfaces, playback, queue, recommendations, sync and
                          backup logic. No UI, no network, no database - fully unit-tested.
  YtMusicPlayer.YouTube   YouTube search and streams (YoutubeExplode), YouTube Data API, Google
                          OAuth, Google Drive store for sync, GitHub releases - behind Core interfaces
  YtMusicPlayer.Data      Local library: SQLite with EF Core, migrations, repositories
  YtMusicPlayer           .NET MAUI app: XAML views + view models (MVVM), audio player, platform code
tests/                    xUnit tests for Core, Data and YouTube (295 tests)
installer/, build/        Windows installer (Inno Setup) and the release build script
.github/workflows/        CI on every push, signed release builds on every version tag
```

- **MVVM** with [CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/)
  source generators; views never talk to services directly
- **Dependency injection**: everything is wired in `MauiProgram.cs` (composition root)
- **Dependency inversion**: the app depends on interfaces from `Core` (`ITrackSearchService`,
  `IAudioStreamResolver`, `IAudioPlayer`, `ILibrarySyncRepository`, ...), never on concrete libraries,
  so YouTube or the player can be swapped without touching the logic
- Patterns where they earn their place: *Facade* (`PlayerService`), *Adapter*
  (`MediaElementAudioPlayer`), *Decorator* (`OfflineFirstStreamResolver` plays a downloaded file
  before asking YouTube), *Strategy* (stream resolvers), *Observer* (library change notifications)

Some of the more interesting parts:

- **Sync without a server.** Each device works with its own SQLite database (so the app works
  offline) and exchanges gzip-compressed JSON files in the app's hidden
  [appDataFolder](https://developers.google.com/workspace/drive/api/guides/appdata) on Google Drive.
  Merging is "last writer wins" per item with *tombstones* for deletions; plays are only ever added.
  History is split into monthly files, so a normal sync transfers only the current month.
- **Smooth lists on a phone.** Profiling-driven work on scrolling and page switches: horizontal
  shelves parked off-screen and restored in steps, RecyclerView tuning, view counts fetched in
  batches of 50 and applied when scrolling stops, full AOT compilation for Android.
- **Diagnosing crashes without a cable.** The app reads Android's own crash records
  (`ApplicationExitInfo`), decodes the native *tombstone* (a protobuf file) into readable stacks and
  log lines, and runs a main-thread watchdog that captures what blocked the UI before an ANR. That is
  how a garbage-collector crash and two "not responding" kills were found and fixed.
- **Data that lasts.** Database migrations with tests, a format version in every sync and backup file
  (an older app never overwrites data from a newer one), backups that restore by merging.

## Build from source

Requirements: Visual Studio 2026 with the **.NET Multi-platform App UI** workload (Android SDK API 36
for Android), .NET 10 SDK.

1. Open `YtMusicPlayer.sln`
2. Select **Windows Machine** (or an Android device / emulator) as the target
3. Press **F5**

Tests: **Test → Run All Tests**, or `dotnet test tests/YtMusicPlayer.Core.Tests` (and the other two).

## Google sign-in setup (optional)

To sign in, see your YouTube playlists and sync your library between devices, create your own OAuth
client (free); the app never ships anyone's credentials:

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
   SHA-1 of your signing certificate: `keytool -list -v -keystore "<keystore>"`. For debug builds
   that is the .NET Android debug keystore (`%LOCALAPPDATA%\Xamarin\Mono for Android\debug.keystore`,
   password `android`).
8. Open the client → *Advanced settings* → enable **Custom URI scheme** → *Save*.
9. Save the client id as `src/YtMusicPlayer/google-client.android.local.json`:
   `{ "android": { "client_id": "....apps.googleusercontent.com" } }` (Android clients have no secret).

The files are git-ignored (`*.local.json`) and embedded into the app at build time: Windows builds
take the Desktop client, Android builds the Android one.

While the Google Cloud app is in *Testing* status, Google ends the session after 7 days. For personal
use (under 100 users) you can press *Publish app* on the *Audience* page without verification: users
then click through an "unverified app" warning once, and the session no longer expires weekly.

How it works: OAuth 2.0 authorization code flow with PKCE. On Windows the Google page opens in the
system browser and the redirect comes to a loopback address (`http://127.0.0.1:<random port>/`,
RFC 8252); on Android it opens in a Chrome Custom Tab and the redirect comes back through the custom
URI scheme `com.ytmusicplayer.app:/oauth2redirect`. Tokens are kept in the OS secure storage. The app
asks for read-only access to YouTube and access to its own Drive folder only, not to your files.

## Your data

- Everything lives in a local SQLite database on each device (Windows: `%LOCALAPPDATA%`, Android: the
  app's private storage). Downloads go to your Music folder on Windows and the app's folder on Android.
- When signed in, the library is synced through the hidden app folder of **your** Google Drive.
  It is tied to your OAuth client: keep the Google Cloud project, a new client can't see the old files.
- **Settings → Backup**: *Save to file* writes everything (likes, playlists, the whole history,
  search history, settings) to one zip of readable JSON; *Restore* merges a backup back without
  deleting or overwriting anything newer. A copy is also made automatically every week (the last 5
  are kept), and before every restore.

## Release builds

A release is built by GitHub Actions when a version tag is pushed:

```
git tag v1.2.0
git push origin v1.2.0
```

The [release workflow](.github/workflows/release.yml) runs the tests, builds the signed APK, the
Windows installer and the portable zip, and publishes them as a GitHub release (which is what the app's
update check finds). It needs these repository secrets (*Settings → Secrets and variables → Actions*):

| Secret | Contents |
| --- | --- |
| `ANDROID_KEYSTORE_BASE64` | the signing key file, base64: `[Convert]::ToBase64String([IO.File]::ReadAllBytes("ytmusicplayer.keystore"))` |
| `ANDROID_KEYSTORE_PASSWORD` | its password |
| `GOOGLE_CLIENT_DESKTOP` | contents of `google-client.local.json` (optional) |
| `GOOGLE_CLIENT_ANDROID` | contents of `google-client.android.local.json` (optional) |

Android updates install over the installed app only when signed with the **same key**, so the key is
created once and kept safe (with a backup copy):

```
keytool -genkeypair -v -keystore ytmusicplayer.keystore -alias ytmusicplayer -keyalg RSA -keysize 2048 -validity 36500
```

To sign local release builds with it too, copy `src/YtMusicPlayer/signing.local.props.example` to
`signing.local.props` (git-ignored) and fill in the paths. A local Windows build:
`powershell -File build\publish-windows.ps1 -Version 1.2.0` (needs [Inno Setup 6](https://jrsoftware.org/isinfo.php)).

## License

[MIT](LICENSE)
