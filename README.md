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

## License

[MIT](LICENSE)
