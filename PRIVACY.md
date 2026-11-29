# Privacy policy - YtMusicPlayer

YtMusicPlayer is a personal, non-commercial, open-source music player. It has no server of its own
and collects nothing about you.

**What the app stores, and where**
- Your library (likes, playlists, listening and search history, settings) is kept in a database on
  your own device.
- If you sign in with Google, the same library is synced through a hidden folder of the app in
  **your own** Google Drive (`drive.appdata` permission). The app can see only that folder, not your
  files. Nobody else, including the developer, has access to it.
- Sign-in tokens are kept in the secure storage of your device's operating system.

**What the app asks Google for**
- `youtube.readonly`: read-only access to your YouTube playlists and the view counts of videos.
  The app never changes anything on your YouTube account.
- `drive.appdata`: the app's own hidden folder on your Drive, for syncing your library.
- Your basic profile (name, e-mail, picture) to show which account is signed in.

Data from Google APIs is used only to show it to you inside the app, and is never sent to the
developer or any third party. Use of information received from Google APIs adheres to the
[Google API Services User Data Policy](https://developers.google.com/terms/api-services-user-data-policy),
including the Limited Use requirements.

**Removing your data**
- Uninstalling the app removes its data from the device (backups you saved yourself stay where you
  put them).
- To remove the synced copy, revoke the app's access at
  [myaccount.google.com/permissions](https://myaccount.google.com/permissions); the app's hidden Drive
  folder can be deleted in Google Drive settings → *Manage apps*.

**Other services**: music is streamed from YouTube, and the app checks GitHub once a day for a newer
release. Their own privacy policies apply to those requests.

Questions: open an issue at https://github.com/ZhuMaks/YtMusicPlayer/issues.
