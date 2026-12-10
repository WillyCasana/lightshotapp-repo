# PointSnap

<img src="assets/SnapMark.png" alt="PointSnap icon" width="96" />

**Capture. Point. Communicate.**

PointSnap (formerly SnapMark) is a lightweight screenshot and annotation tool for Windows 10/11: capture → annotate → copy → paste into Teams or any other app.

It runs in the system tray, lets you capture a screen region, and gives you quick tools to annotate, redact, save and copy your image.

## Features

- Region capture with a frozen screen: menus, tooltips and hover states are captured exactly as you saw them
- Works across multiple monitors with different scaling (per-monitor DPI aware)
- System tray app with a configurable global shortcut
- Annotation tools (keyboard shortcut in brackets):
  - Hand / pan (`V`), Pen (`P`), Highlighter (`H`)
  - Arrow (`A`), Line (`L`), Rectangle (`R`): draw, then drag to move
  - Text (`T`): click to add, drag to move, double-click to edit
  - Step (`N`): numbered markers 1, 2, 3…
  - Pixelate (`B`): irreversibly redact sensitive areas
  - Eraser (`E`)
- Compact icon toolbar (navigation | annotation | history | Save ▾ / Copy); hover a tool for its name and shortcut
- Properties row shows only what the selected tool uses: color and S/M/L width, font size, marker size or pixel block size
- In narrow windows the toolbar stays on one line; less-used tools move to the **More** (…) menu
- Full undo/redo (`Ctrl+Z`, `Ctrl+Y` / `Ctrl+Shift+Z`) for drawing, moving, editing and erasing
- `Ctrl+S` instant save as PNG, `Ctrl+Shift+S` Save As (`PNG`, `JPG`, `BMP`), `Ctrl+C` copy
- Optional automatic copy to the clipboard after each capture
- History window with thumbnails of saved captures
- Start with Windows option

## Requirements

- Windows 10 or Windows 11
- 64-bit OS (for the generated installer/build)

## Install (Recommended)

Use the generated installer:

- `dist/PointSnap-Setup-1.1.0.exe`

This installs the app in Program Files, adds a Start Menu shortcut, and supports uninstall.
It upgrades an existing SnapMark or LigthShotApp installation in place (same installer AppId).

## Run from source (Developer)

```powershell
dotnet run --project .\SnapMark.csproj
```

## Build

```powershell
dotnet build -c Debug
dotnet build -c Release
```

## Create portable publish

```powershell
dotnet publish .\SnapMark.csproj -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true /p:PublishTrimmed=false /p:RestoreIgnoreFailedSources=true -o .\publish\win-x64
```

## Create installer (Inno Setup)

Prerequisite: Inno Setup 6 installed. Run the publish step above first.

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" ".\installer\SnapMark.iss"
```

Output: `dist/PointSnap-Setup-1.1.0.exe`

## How to use

1. Start the app.
2. Use the configured shortcut (default: `Print Screen`) or the tray menu **Take Screenshot**.
3. Drag to select the region (`Esc` or right-click cancels).
4. Annotate with the toolbar.
5. Copy (`Ctrl+C`) and paste, or Save (`Ctrl+S`; Save As via the arrow next to Save).

## Settings

From the tray menu **Open Settings**, you can:

- Change the default save folder
- Change the screenshot shortcut (conflicts with other apps are detected before saving)
- Copy each capture to the clipboard automatically
- Start PointSnap when you sign in to Windows

Settings are stored in `%LOCALAPPDATA%\SnapMark\settings.json`; errors are logged to `%LOCALAPPDATA%\SnapMark\log.txt`.

## Naming and upgrade continuity

Only the display name changed to PointSnap. The executable (`SnapMark.exe`), namespaces, the settings folder, the `Run` registry value, the single-instance mutex and the installer AppId keep the SnapMark identity so existing installations, settings and "Start with Windows" keep working. Renaming those requires a migration step.

## Project structure

- `src/Capture` - screen capture
- `src/UI` - windows, capture overlay, annotation toolbar/editor, history
- `src/Annotations` - annotation styles and undo/redo
- `src/Core` - settings, hotkey, logging, startup registration
- `assets` - app icon
- `installer` - Inno Setup script (`.iss`)
