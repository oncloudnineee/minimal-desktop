# minimal desktop

A quiet, dark, monochrome setup for Windows 11: a live clock wallpaper, a minimal dock, a daily checklist, and scripts that strip out the nags. Everything only touches your own user settings (no admin), and every change has an undo.

## What's inside

| Folder / file | What it does |
| --- | --- |
| `apply-minimal-desktop.ps1` | Dark monochrome wallpaper, dark mode, transparency, accent color from the wallpaper, hidden desktop icons, slim auto-hiding taskbar. Backs up your settings first. |
| `undo-minimal-desktop.ps1` | Restores everything the apply script changed. |
| `cleanup-windows.ps1` | Removes Start menu recommendations, tips, account nags and the lock-screen "fun facts", and switches to silent system sounds. |
| `undo-cleanup-windows.ps1` | Puts all of that back. |
| `live-wallpaper/` | **Minimal Clock**: a live wallpaper with clock, date, greeting and a thin day-progress line, for [Lively Wallpaper](https://www.rocksdanister.com/lively/). `MinimalClock-Lively.zip` is the same thing packaged for Lively. |
| `wallpaper-engine/` | A richer version of the clock for Wallpaper Engine, with layouts, font styles and now-playing. |
| `dock/` | **Minimal Dock**: a row of monochrome app icons pinned to the desktop. Uses almost nothing while idle. |
| `checklist/` | **Today List**: a small desktop checklist. Finished tasks clear at midnight; unfinished ones carry over. Tasks are a plain text file you can edit in Notepad. |
| `lock-screen/` | Sets a lock-screen picture and turns off the tips overlay, with an undo script. |
| `opera-gx-mod/` | A matching Opera GX browser mod. |
| `tools/serve.ps1` | Tiny local server for previewing the wallpapers in a browser. |

## Quick start

```powershell
# 1. Theme the desktop (undo any time with undo-minimal-desktop.ps1)
powershell -ExecutionPolicy Bypass -File .\apply-minimal-desktop.ps1

# 2. Optional: remove Start menu and lock-screen nags
powershell -ExecutionPolicy Bypass -File .\cleanup-windows.ps1

# 3. Build the dock and the checklist (uses the C# compiler that ships with Windows, no SDK needed)
powershell -ExecutionPolicy Bypass -File .\dock\build.ps1
powershell -ExecutionPolicy Bypass -File .\checklist\build.ps1
```

The built apps land in `dock\app\` and `checklist\app\`.

### Configuring the dock

Minimal Dock reads `%APPDATA%\MinimalDock\apps.txt`, one app per line:

```
Label | glyph hex (Segoe Fluent Icons) | AppID
```

Get AppIDs with `Get-StartApps` in PowerShell.

### Fonts for Today List (optional)

Today List looks best with [Inter Tight](https://fonts.google.com/specimen/Inter+Tight) and [Instrument Serif](https://fonts.google.com/specimen/Instrument+Serif) (both free, SIL Open Font License). Put the `.ttf` files in `checklist\app\Fonts\`. Without them it falls back to Segoe UI and Georgia.

## Bring your own artwork

The original setup used a wallpaper image I didn't make, so it isn't included here. To use your own:

- **Wallpaper Engine version:** save your image as `wallpaper-engine\bg.png` (you can also pick an image from the wallpaper's settings).
- **Lock screen:** save it as `lock-screen\lock.jpg`.
- **Opera GX mod:** add `opera-gx-mod\icon_512.png`, `opera-gx-mod\wallpaper\dark.jpg` and `opera-gx-mod\wallpaper\light.jpg`.

The Lively clock and `wallpaper-dark-mono.png` need no extra images.

## Requirements

Windows 11 and Windows PowerShell 5.1 (built in). Lively Wallpaper or Wallpaper Engine only if you want the live clock.

## License

[MIT](LICENSE) © 2026 Pranav Rajeev
