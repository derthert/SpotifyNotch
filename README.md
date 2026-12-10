<div align="center">

# SpotifyNotch

**A Dynamic Island style now-playing notch for Spotify on Windows.**

The current track always sits at the top center of your screen. Hover over it and it expands with album art, a seek bar and playback controls.

<img src="docs/hero.svg" alt="SpotifyNotch expanded at the top of a Windows desktop, showing album art, track info, a seek bar and playback controls" width="100%">

[![Release](https://img.shields.io/github/v/release/derthert/SpotifyNotch?style=flat-square&color=1DB954)](https://github.com/derthert/SpotifyNotch/releases/latest)
[![Build](https://img.shields.io/github/actions/workflow/status/derthert/SpotifyNotch/release.yml?style=flat-square)](https://github.com/derthert/SpotifyNotch/actions)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue?style=flat-square)](LICENSE)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=flat-square&logo=windows)

[Install](#install) · [Commands](#commands) · [Features](#features) · [Development](#development)

</div>

---

## Install

One command. In **PowerShell**:

```powershell
irm https://raw.githubusercontent.com/derthert/SpotifyNotch/main/install.ps1 | iex
```

or in **CMD**:

```cmd
powershell -NoProfile -ExecutionPolicy Bypass -c "irm https://raw.githubusercontent.com/derthert/SpotifyNotch/main/install.ps1 | iex"
```

<img src="docs/terminal.svg" alt="Terminal output of the one-command install followed by spotifynotch status" width="720">

The installer:

1. Installs the **.NET 8 Desktop Runtime** if it is missing (one time)
2. Downloads the latest release into `%LOCALAPPDATA%\SpotifyNotch`
3. Adds the `spotifynotch` command to your PATH
4. Sets SpotifyNotch to start with Windows
5. Starts the app

No admin rights needed. To skip autostart, set `$env:SPOTIFYNOTCH_NO_AUTOSTART=1` before installing.

## Commands

After installing, open a **new terminal**. Everything is managed with `spotifynotch`:

| Command | What it does |
| --- | --- |
| `spotifynotch start` | Start the app |
| `spotifynotch stop` | Stop the app |
| `spotifynotch restart` | Restart the app |
| `spotifynotch status` | Show version, running state and autostart |
| `spotifynotch autostart on` | Start with Windows |
| `spotifynotch autostart off` | Do not start with Windows |
| `spotifynotch update` | Update to the latest release (keeps your autostart choice) |
| `spotifynotch uninstall` | Remove everything (files, PATH entry, autostart) |
| `spotifynotch help` | List all commands |

## Features

<img src="docs/collapsed.svg" alt="SpotifyNotch collapsed: a small black notch with album art, track title and an equalizer" width="100%">

- **Collapsed:** a black notch stuck to the top edge with rounded bottom corners and curved "ears", showing a small cover, the track title and an equalizer while music plays.
- **Expanded (on hover):** springs open with a large cover, title, artist, album and a soft blurred backdrop of the art.
- **Draggable seek bar** to jump anywhere in the track.
- **Controls:** previous, play/pause, next, shuffle and repeat (playlist / single track).
- **Colors from the cover:** the equalizer and active buttons pick up the album art's color.
- Shrinks when Spotify is closed; click the logo to open Spotify.
- Hidden from the taskbar and Alt+Tab, never steals focus.
- Sharp on high DPI displays (Per-Monitor V2) with vector icons.
- Right click > **Quit**.

### How it works

Track info and controls come from Windows' built-in media session API
([`GlobalSystemMediaTransportControlsSessionManager`](https://learn.microsoft.com/uwp/api/windows.media.control.globalsystemmediatransportcontrolssessionmanager)),
so **no Spotify account, API key or login is needed**. The Spotify desktop app just has to be running.

## Requirements

- Windows 10 (2004 / build 19041) or Windows 11
- Spotify desktop app
- .NET 8 Desktop Runtime (installed automatically)

## Development

```powershell
git clone https://github.com/derthert/SpotifyNotch.git
cd SpotifyNotch
dotnet run --project src
```

Build the release package (`dist/SpotifyNotch-win-x64.zip`):

```powershell
./build.ps1
```

Try a local package with the installer:

```powershell
$env:SPOTIFYNOTCH_ZIP = "$PWD\dist\SpotifyNotch-win-x64.zip"; ./install.ps1
```

### Project layout

```
docs/              README images
src/               WPF app (C#, .NET 8)
scripts/           The `spotifynotch` command (cmd + PowerShell)
install.ps1        One-command installer
build.ps1          Builds the release package
.github/workflows  Builds on every push, publishes new versions
```

### Releasing

Bump `<Version>` in `src/SpotifyNotch.csproj` (for example `1.1.0`) and push to `main`. GitHub Actions builds the package and publishes `v1.1.0` if it does not exist yet; `spotifynotch update` then moves everyone to it.

## Contributing

Issues and pull requests are welcome. For bigger changes, please open an issue first.

## License

[MIT](LICENSE). Spotify is a trademark of Spotify AB. This project is not affiliated with or endorsed by Spotify.
