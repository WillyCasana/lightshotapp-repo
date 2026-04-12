# LigthShotApp

LigthShotApp is a lightweight screenshot and annotation tool for Windows 10/11, inspired by Lightshot.

It runs in the system tray, lets you capture a screen region, and gives you quick tools to annotate and save/copy your image.

## Features

- Region screenshot capture
- System tray app with global shortcut
- Annotation tools:
  - Hand (pan)
  - Pen
  - Arrow (draw + move)
  - Line (draw + move)
  - Rectangle (draw + move)
  - Text (add, drag, double-click to edit)
  - Eraser (ink, text, arrows, lines, rectangles)
- Save as `PNG`, `JPG`, or `BMP`
- Copy result to clipboard
- Customizable screenshot shortcut from Settings

## Requirements

- Windows 10 or Windows 11
- 64-bit OS (for the generated installer/build)

## Install (Recommended)

Use the generated installer:

- `dist/LigthShotApp-Setup-1.0.0.exe`

This installs the app in Program Files, adds Start Menu shortcut, and supports uninstall.

## Run from source (Developer)

1. Open a terminal in the project folder.
2. Run:

```powershell
dotnet run --project .\LigthShotApp.csproj
```

## Build

Debug build:

```powershell
dotnet build -c Debug
```

Release build:

```powershell
dotnet build -c Release
```

## Create portable publish

```powershell
dotnet publish .\LigthShotApp.csproj -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true /p:PublishTrimmed=false /p:RestoreIgnoreFailedSources=true -o .\publish\win-x64
```

## Create installer (Inno Setup)

Prerequisite: Inno Setup 6 installed.

Compile installer script:

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" ".\installer\LigthShotApp.iss"
```

Output:

- `dist/LigthShotApp-Setup-1.0.0.exe`

## How to use

1. Start the app.
2. Use the configured shortcut (default: `PrintScreen`) or tray menu **Take Screenshot**.
3. Drag to select the capture region.
4. Annotate with the toolbar.
5. Save or copy.

### Toolbar tips

- The selected tool button is highlighted.
- A status strip shows the current tool.
- In `Text` tool:
  - Single click creates text
  - Drag moves text
  - Double-click edits text
- In `Arrow`, `Line`, and `Rectangle` tools:
  - Drag to draw
  - Click and drag existing shape to move

## Settings

From tray menu **Open Settings**, you can:

- Change default save folder
- Change screenshot shortcut key + modifiers

## Project structure

- `src/Capture` - capture logic
- `src/UI` - windows, overlay, annotation toolbar/editor
- `src/Core` - settings, hotkey, shared services
- `installer` - installer script (`.iss`)

## Known notes

- App name is currently spelled `LigthShotApp` in code and output files.
