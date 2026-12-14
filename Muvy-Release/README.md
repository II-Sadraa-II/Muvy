# Muvy

Muvy is a premium, fully offline local music player for Windows 10 and Windows 11.
It plays your own audio files, reads their tags and cover art, and keeps playlists,
likes, listening history, the playback queue and preferences in a local SQLite database.

There are no accounts, ads, subscriptions, online services or AI features. Muvy never
uploads anything and works without a network connection.

## Install

Run `Muvy-Setup.exe` and follow the wizard. The installer is per-user by default and
does not require administrator rights. Setup creates a Start Menu shortcut, offers an
optional desktop shortcut, and installs a self-contained x64 build, so no separate
.NET runtime is needed.

Uninstalling keeps your library database, playlists and settings unless you explicitly
choose to remove them in the uninstall confirmation. Your music files are never modified.

`Muvy.exe` in this folder is the same portable self-contained build; it can be run
directly without installing.

## Features

- **Local library** â€” import files or folders, recursive scanning, multiple folders,
  rescan, missing-file detection, duplicate detection, metadata editing and artwork cache.
- **Formats** â€” MP3, WAV, FLAC, AAC, M4A, OGG and WMA. OGG uses NAudio.Vorbis; the
  other formats use the Windows Media Foundation codecs included with Windows 10/11.
- **Playback** â€” persistent player bar, play/pause, previous/next, seek, volume,
  shuffle, repeat off/one/all, gapless preloading, crossfade, playback speed,
  sleep timer and a live spectrum visualizer. Playback continues while you browse.
- **10-band equalizer** with presets and custom profiles. Filters are applied to the
  real audio stream, not only drawn on screen.
- **Playlists** â€” create, rename, delete, duplicate, add/remove songs, drag to reorder,
  custom artwork, total duration and count, M3U import/export.
- **Queue** â€” view and edit upcoming tracks, play next, add to queue, remove, reorder,
  clear, auto-save and restore.
- **Now Playing** â€” large artwork, animated artwork-derived backdrop, lyrics from
  embedded tags or a `.lrc`/lyrics file, queue access and visualization.
- **Library pages** â€” Home dashboard, Songs, Albums, album detail, Artists, artist
  detail, Playlists, playlist detail, search, Liked Songs and Listening History.
- **Direct-URL downloads** â€” paste a direct audio link, choose a folder, watch the
  progress and cancel if needed. Muvy saves the file and imports it into your library.
- **Five themes** â€” Midnight, Aurora, Pure, Emerald and Glass. Themes apply instantly
  and are remembered after restart. Glass uses layered translucent surfaces.
- **Windows integration** â€” system tray with playback menu, minimize to tray, optional
  startup with Windows, global media keys, Windows media session (SMTC) and desktop
  notifications.
- **Settings** â€” appearance, sidebar, animations, artwork options, audio device,
  crossfade, default volume, speed, equalizer, music folders, rescanning, artwork cache,
  database backup/restore, startup, tray, notifications and shortcuts.

## Themes

Ten built-in themes, selectable in **Settings â†’ Appearance**:

| Theme | Look |
| --- | --- |
| Midnight | Charcoal surfaces, soft violet accent |
| Aurora | Purple/electric blue neon on deep night |
| Pure | White surfaces, dark text, minimal accent |
| Emerald | Forest green surfaces, emerald highlight |
| Glass | Translucent layered panels with a cool glow |
| Crimson Noir | Obsidian black, bold crimson accent, cinematic |
| Arctic Wave | Deep navy blues, ice-blue accent, futuristic |
| Royal Gold | Obsidian and charcoal, champagne gold luxury |
| Sunset Ember | Warm charcoal and brown, burnt-orange glow |
| Deep Ocean | Deep navy-teal depths, turquoise accent |

## Keyboard and media keys

- `Space` â€” play/pause (when a text box is not focused)
- Media Play/Pause, Next Track and Previous Track keys â€” work globally through the
  Windows media session
- `Ctrl+F` â€” focus library search on the current page
- `Esc` â€” clear the search box or close an overlay
- `Enter` â€” run the top search

## Data and privacy

Everything is stored under `%LOCALAPPDATA%\Muvy`:

- `muvy.db` â€” SQLite database (library index, playlists, likes, history, queue, settings)
- `artwork\` â€” cached cover art
- `playlist-artwork\` â€” custom playlist covers
- `muvy-error.log` â€” only created if an unhandled error occurs

The database stores file paths and metadata, never audio data. Settings offers database
backup/restore. Deleting this folder resets Muvy to a fresh state; the music files are
not affected.

Downloads go to the folder shown on the Downloads page (by default
`%USERPROFILE%\Music\Muvy Downloads`). You can change it at any time; the choice is
saved.

## Build from source

Requirements:

- Windows 10/11 x64
- .NET 10 SDK
- Inno Setup 6 (only for building the installer)

```powershell
dotnet restore Muvy.sln
dotnet build Muvy.sln -c Release
dotnet test tests/Muvy.Tests/Muvy.Tests.csproj -c Release
dotnet publish src/Muvy.App/Muvy.App.csproj -c Release -r win-x64 --self-contained true -o publish
```

The published `publish\Muvy.exe` is a single self-contained executable.

Build the installer with Inno Setup:

```powershell
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\Muvy.iss
```

The source tree is organised as:

| Project | Responsibility |
| --- | --- |
| `Muvy.App` | WPF application, views, view models, themes, dialogs, playback service |
| `Muvy.Core` | Domain models, queue planner, settings model, formatting |
| `Muvy.Audio` | NAudio engine, decoding, equalizer, speed, visualizer, devices |
| `Muvy.Library` | Metadata reading/writing, scanning, library and playlist services |
| `Muvy.Data` | SQLite database, stores, artwork cache |
| `Muvy.Infrastructure` | Tray icon, global hotkeys, startup, media session |
| `tests/Muvy.Tests` | xUnit tests for library, metadata, audio, queue, playlists, DB |

Dependencies are pinned: NAudio 3.3.0, NAudio.Vorbis 3.0.0, TagLibSharp 2.3.0,
Microsoft.Data.Sqlite 10.0.16 and CommunityToolkit.Mvvm 8.4.2.

## Tests

The test suite generates real WAV/MP3/FLAC/M4A/WMA files with tags and embedded artwork,
uses a real OGG Vorbis asset, and checks:

- importing, metadata, artwork extraction, folder scanning, missing files, duplicates
- decoding every supported format
- audio equalizer gain changes and visualizer energy
- engine playback, pause, seek and crossfade preload on a real output device
- queue planning, shuffle, repeat, reorder
- playlist persistence and ordering, favorites, history
- settings, theme, queue and last-position persistence, plus database backup/restore

## Known limitations

- FLAC, M4A/AAC and WMA decoding depends on the Media Foundation codecs that ship with
  Windows 10/11; Muvy does not bundle a separate codec pack.
- The Glass theme is a translucent layered design rendered in-app, not desktop acrylic.
- The player targets Windows 10 2004 (build 19041) or newer, x64.
- The downloader accepts direct audio links only. It does not work with streaming pages,
  logins, DRM or paywalls, and you must have the right to keep what you download.
- Muvy is an independent project; it is not affiliated with Spotify or any other service.

## Licenses

Muvy is an independent application. Third-party components and their licenses are listed
in `LICENSES/`. Muvy itself is Copyright Â© 2026 and all rights are reserved.
