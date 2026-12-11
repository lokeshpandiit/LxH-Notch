# LxH Notch — Windows 11

LxH Notch is an original C# / WPF desktop productivity hub. The compact, top-centred OLED-dark pill expands on hover and includes theme-aware Living Eyes, rounded widget cards, and quick navigation.

## Project layout

This repository stores the reproducible source package as small base64 text chunks under `source/archive-parts/`. The Windows CI workflow joins the chunks, verifies the SHA-256, extracts the project, builds it, and publishes a Windows x64 build artifact.

**Source archive SHA-256**

`38a835b092a8304661320bfc81a65daae1073f49c58541c5b30d3cd8af717c72`

## Study tab — isolated integration

The Study option is a separate section in LxH Notch, but its original Python Study Mode engine runs as a companion process. The WPF app does not reimplement or replace the engine's timer, blocker, watchdog, Parent Break, F9/F10 shortcuts, tasks, password exit, or daily records.

Compatibility safeguards:
- The launcher prefers an existing stable installation at `C:\LxH_One_SlatePro`. When found, it launches that installation and does not rewrite its config, timer state, tasks, records, or startup settings.
- If no existing installation is found, it installs only the supplied engine source under `%LOCALAPPDATA%\LxHNotch\StudyMode` and creates an isolated Python `.venv`.
- Python packages are installed only inside that dedicated virtual environment; no global Python environment is modified.
- Windows sign-in startup is optional and scoped to one current-user Run value, `LxHNotchStudyMode`.
- Private config, password, timer state, task content, and personal study history are not committed.
- Legacy installer/updater scripts are excluded because they contain broad commands that can terminate unrelated Python processes.

The original `study_mode.pyw`, `blocker.py`, `watchdog.pyw`, and `watchdog.vbs` from the supplied archive are preserved byte-for-byte in the integrated source package.

## Current implementation

- Floating topmost notch; hover expansion and click toggle
- Theme-aware Living Eyes with blink and customization controls
- Home, Files, Clipboard, Focus, Notes, Settings, and Study tabs
- Local settings and Notes
- Opt-in local clipboard history
- File Shelf drag-and-drop
- Basic CPU, RAM, battery, and network cards
- Isolated Study Mode companion launcher

## Build on Windows 11

Requirements: Windows 11 and the .NET 8 SDK with WPF support.

```powershell
dotnet restore .\LxH-Notch\src\LxH.Notch\LxH.Notch.csproj
dotnet build .\LxH-Notch\src\LxH.Notch\LxH.Notch.csproj -c Release
dotnet run --project .\LxH-Notch\src\LxH.Notch\LxH.Notch.csproj
```

The GitHub Actions workflow performs the archive integrity check, Python syntax check, .NET restore/build, and Windows x64 publish. The resulting ZIP/build artifact is available from the Actions run.

## Not yet implemented

Windows media-session integration and album art, Calendar provider sync, Weather provider, detailed app-by-app screen-time analytics, phone QR transfer, file converters, system tray, full startup/settings UI, installer, and multi-monitor/DPI polish remain on the roadmap. The UI does not fabricate live values for unfinished integrations.

## Privacy

LxH Notch settings are stored under the current user's local application data. Clipboard capture is opt-in and local. The Study Mode engine's private data remains on the user's PC and is not part of this public repository.

This is an original LxH implementation; it does not include proprietary Vayli source code, branding, or artwork.
