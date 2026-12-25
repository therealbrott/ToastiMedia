# Updates, tray and window behaviour

Design for version 1.1.0. Code: `src/Services/Updater.cs`, `src/Services/MediaKeys.cs`, `src/Ui/MainWindow.Shell.cs`.

## Goal

ToastiMedia is a folder, put in place by the Setup file or unzipped by hand. Both update the same way. About ten people use it, some on slow PCs with slow internet. Updates should arrive by themselves, download little, never interrupt a video, and never leave a broken app.

## A release

A GitHub release tagged `vX.Y.Z` has three files, all made by `build.ps1`:

- `ToastiMedia-Setup-X.Y.Z.exe`: for new users. Installs into `%LOCALAPPDATA%\Programs\ToastiMedia` for one user. The updater never uses it.
- `ToastiMedia-win-x64.zip`: the whole app, for people who want no installer, and what the updater reads from.
- `files.json`: every file in the zip with its size and SHA-256.

A release is uploaded as a draft and published only when both files are there, so the app never sees half a release.

## Checking

- Five seconds after start, then every 12 hours while running, the app asks `api.github.com` for the latest published release. Drafts and pre-releases are not returned.
- Nothing about the user is sent. GitHub sees an IP address, as with any website.
- Only a higher version than the running one counts, so an update can never be a downgrade.
- No internet, or GitHub refusing, is silent for automatic checks. "Check now" in Settings shows the reason.

## Downloading

1. Fetch `files.json` and compare its SHA-256 with the digest GitHub reports for it. Stop if they differ.
2. Refuse any path that would land outside the app folder, or in `data` or `update`.
3. Hash the app's own files. Files that already match are left alone.
4. Read only the changed files out of the remote zip with HTTP range requests. A normal update is a few MB instead of 165 MB.
5. Put each one in `update\new` and check its size and SHA-256. Any mismatch deletes `update\new` and stops.

If the app folder can't be written to, the app only says a new version exists and links to the page.

When everything is there and checked, `update\ready.json` records the version and files. It survives a crash or a shutdown.

## Installing

Installing happens at the start of the next run, before the window or the video engine load. It never happens while quitting, because Windows gives apps only seconds when it shuts down. "Restart now" and the pop-up start a new copy that waits for the old one to close.

1. Wait for a lock that belongs to this app folder. If another ToastiMedia from the same folder is running, leave the update for later.
2. Check every staged file's hash again.
3. Write `update\swapping`, and a `Repair ToastiMedia.cmd` next to the app.
4. Move each old file to `update\old` and the new one into its place. Each move is retried for a few seconds, because virus scanners briefly lock new files.
5. Remove the journal and the repair file, and start the new version with the same file to play.

If a move fails, every old file goes back, and Settings says why with a link to the page. That version isn't tried again unless the user asks. If power is lost halfway, the next start puts the old files back. If the app can't start at all, `Repair ToastiMedia.cmd` does the same from outside.

Settings, history, the `portable` marker and `data` are never touched.

## Settings

- Look for new versions (on). Off never checks by itself.
- Automatic updates (on). Off only tells the user, who then chooses.
- Update notifications (off, but switched on when the user turns automatic updates off). Off keeps updates quiet: they install the next time the app opens.

## Pop-up

`src/Ui/BreadPop.cs`, a small window that never takes the keyboard. It exists only while it is showing.

- **Automatic updates on:** when an update is downloaded, it counts down 5 seconds and restarts the app. Cancel leaves the update for the next start, and offers Settings. It stays while the mouse is on it, and the count starts over when the mouse leaves.
- **Automatic updates off:** it offers "Update now" and "Not now". "Not now" is remembered for that version.
- It waits until nothing has played for 8 seconds, and there are no downloads, captions, open browser, or queue that would be lost. It also waits while Windows reports a full-screen app. Starting playback during the count stops it.
- The app comes back as it was: in the tray, minimised, or behind other windows.
- It restarts only once for each version, so an update that can't go in never causes a loop.

## Trust

Security rests on HTTPS and the GitHub account. Someone who takes over that account could ship a bad update. Signing releases with a separate key would close that gap, but the key would then need safe keeping. Not done for ten users.

## Tray and window

- Minimize button: taskbar (default) or tray. Close button: quit (default) or tray.
- In the tray, music, downloads and the phone remote keep going. The tray icon shows and hides the window, and its menu has play, next, previous, check for updates and quit.
- Windows shutting down, "Quit" and update restarts always really quit, whatever the close setting says.
- Opening a file while the app is in the tray brings the window back.
- Start with Windows (off by default) starts in the tray.
