# ToastiMedia

A fast, themeable video player for Windows that plays almost anything.

## Install

Download the newest `ToastiMedia-Setup` file from [Releases](https://github.com/therealbrott/ToastiMedia/releases/latest) and run it. It installs for your account only, so it needs no admin rights. Works on 64-bit Windows 10 and 11.

Windows may warn about an unknown publisher because the app isn't signed. If you are happy to go ahead, choose **More info**, then **Run anyway**.

**No installer?** Extract `ToastiMedia-win-x64.zip` from the same page, for example into Documents, and open `ToastiMedia.exe`. If you had the zip and move to Setup, your settings come along. Delete the old folder afterwards.

To make it your default player, use Settings, App and data, Open videos with ToastiMedia.

**Slower PC?** ToastiMedia starts in Light mode, which is easiest on the PC. On a faster one, switch it off in Settings for animations, preview pictures and a sharper picture.

## What it does

- **Formats:** MP4, MKV, WebM, MOV, AVI, WMV, FLV, MPEG, TS, VOB, 3GP, OGV, GIF, MP3, FLAC and many more, with hardware decoding.
- **Playlists:** open files, folders, M3U, M3U8, PLS and XSPF. Shuffle, loop, sort, filter and save.
- **Subtitles:** loads matching files by itself, or drop one on the window. Full control of style, position and delay. Press V to turn them off.
- **Languages:** English and Arabic, switched on the first page of Settings.
- **Look:** ten themes, custom colours you can share as text, docked or floating controls, four seek bar styles (one is a baguette), a volume slider that toasts and burns, adjustable animations.
- **Picture and sound:** picture controls, crop, rotate, zoom, 10-band equalizer, loudness levelling, speed from 0.1x to 8x.
- **Phone remote:** scan a code and control playback from a phone browser on the same Wi-Fi. Off until you turn it on.
- **Stremio addons:** add an addon by link to browse catalogs, find subtitles and play direct streams. Torrent results from addons are not played.
- **Updates itself:** checks GitHub when it starts and downloads only what changed. You can switch automatic updates off, or turn on a slice of bread that pops up with 5 seconds to cancel. How it works: [docs/UPDATES.md](docs/UPDATES.md).
- **Mini browser:** YouTube, OSN+ or any site, with optional uBlock Origin Lite, SponsorBlock and Dark Reader. It uses the Edge engine already in Windows and no memory until you open it.
- **Remembers:** your queue, last video and history, each with its own off switch.
- **Your own controls:** change every shortcut, add hotkeys that work inside games and other apps, and pick what each mouse button and the wheel do.
- **Fits into Windows:** the taskbar, volume pop-up and lock screen show what's playing, with its cover, and can control it. Hide in the tray, start with Windows, keyboard and headset media buttons, a mini player (`Ctrl+M`), a sleep timer, and themes that follow Windows' light and dark mode.
- **Your own torrents:** open a .torrent file or paste a magnet link, choose the files you want, and play video or music while it downloads. Press `Ctrl+D`. Other people in a torrent can see your internet address, so only add things you have the right to share.
- **Auto captions (experimental):** written on your PC by a speech model, with nothing uploaded. Off until you turn it on.

## Main shortcuts

| Key | Action | Key | Action |
|---|---|---|---|
| Space | Play or pause | F | Full screen |
| Left, Right | Skip 5 s | Shift + Left, Right | Skip 30 s |
| Up, Down | Volume | M | Mute |
| V | Subtitles on or off | G, H | Subtitle delay |
| [ and ] | Speed | , and . | Step one frame |
| N, P | Next, previous | L | Repeat a section |
| Ctrl + O | Open files | Ctrl + P | Playlist |
| F2 | Settings | F3 | Phone remote |
| Ctrl + W | Mini browser | Y | History |
| Ctrl + M | Mini player | | |

All of them can be changed in Settings, Shortcuts. That page can also make any of them work while another app is in front.

## Your data

Settings, history and captions stay in `%APPDATA%\ToastiMedia`. To keep them beside the app instead, for example on a USB stick, put an empty file named `portable` next to `ToastiMedia.exe`. The app goes online for update checks (you can switch them off), the mini browser and its extensions, links you open, addons you add, torrents you start and caption models you download.

## Build it yourself

Install the .NET 10 SDK, 7-Zip and [NSIS](https://nsis.sourceforge.io), then run `powershell -ExecutionPolicy Bypass -File build.ps1`. Keep the project in a short path. Pushing a tag such as `v1.2.1` builds and publishes a release on GitHub.

## Contributors

| Who | What | Share |
|---|---|---|
| [@therealbrott](https://github.com/therealbrott) | Creator: the idea, features, design decisions, coding, testing and publishing | 37% |
| Claude | Coding, to their direction | 63% |

Shares are a rough estimate of the whole project, not a count of lines.

## Security

Found a hole? Open an issue titled "Security" without the details, and a private way to send them will follow.

## License

Copyright © 2026 therealbrott. Licensed under [GPL v3](LICENSE), with required credit.

- **You can** use it for anything, at home or at work, and share or change it.
- **If you share it or your own version,** share the source code under the same license, and keep the credit written in [NOTICE.md](NOTICE.md).
- **Please don't sell it.** ToastiMedia is free. This is a request, not a rule.

NOTICE.md also lists the software it's built on.
