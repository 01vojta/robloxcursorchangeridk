# Roblox Cursor Changer

Change your Roblox mouse cursors (arrow, far arrow, text beam and the shift-lock dot) with a few clicks.

## Features

- Works with the official Roblox **and** custom launchers: Bloxstrap, Fishstrap, Voidstrap, ExploitStrap and others are found automatically (any launcher that keeps its own Roblox copy or a `Modifications` folder).
- **Survives Roblox updates.** Launchers get the cursors in their `Modifications` folder, which they copy into every new Roblox version. For the official Roblox a tiny tray helper puts them back after each update (you can turn it off).
- **Get a cursor by Roblox ID.** Paste a decal or image ID, or its Creator Store link.
- Pick pictures from your PC (or drag them onto a card), size 32 / 64 / 128 / original, and shrink the picture inside its square.
- **Presets** saved in `%AppData%\RobloxCursorChanger\Presets` with copies of the pictures.
- **Restore defaults** puts Roblox's own cursors back. Your originals are backed up in `%LocalAppData%\RobloxCursorChanger\Backups`.
- Tells you when a new version is on GitHub and updates itself in one click.
- Tiny: the program is about 130 KB and needs nothing extra (it uses the .NET Framework 4.8 that ships with Windows 10 and 11).

## Install

Download `RobloxCursorChangerSetup.exe` from [Releases](https://github.com/01vojta/robloxcursorchangeridk/releases) and run it. It installs just for you (no admin) into `%LocalAppData%\Programs\RobloxCursorChanger`, with desktop and Start menu shortcuts. Uninstall it from Windows Settings > Apps.

Because the program isn't code-signed, Windows SmartScreen may say "Windows protected your PC". Click **More info** > **Run anyway**.

## Why the old "load by ID" didn't work

Since 2025 Roblox's asset download endpoints (`assetdelivery.roblox.com`) answer *"Authentication required"* unless you're logged in. The old version read that error message as if it were the picture, grabbed a random number from it and failed. The new version uses Roblox's public thumbnails API, which needs no login and returns decals and images as transparent PNGs.

## Build it yourself (no Visual Studio needed)

Install the [.NET SDK](https://dotnet.microsoft.com/download) (8 or newer), then:

```powershell
.\build.ps1
```

You get `artifacts\release\RobloxCursorChangerSetup.exe` (installer) and `RobloxCursorChanger-portable.exe`.

## Publishing an update

1. Bump `<Version>` in `src/Directory.Build.props` (for example `2.0.1`).
2. Commit, then push a tag with the same version: `git tag v2.0.1` and `git push origin v2.0.1`.
3. GitHub Actions builds the installer and attaches it to a release. Everyone's app will offer the update next time they open it.

## Project layout

- `src/CursorChanger` – the app (WPF, C#)
- `src/Setup` – the installer, which carries the app inside it
- `src/Shared` – theme, icon and install helpers used by both
- `legacy/` – the old Python version
