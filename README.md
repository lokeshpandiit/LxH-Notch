# LxH Notch — Windows 11

LxH Notch is an original C# / WPF productivity hub for Windows 11. A compact, OLED-dark pill sits at the top of the desktop and opens a modular workspace on hover or click.

## Part 1 — Core Notch UI

The core shell includes:

- Compact top-centred pill with Living Eyes and clock.
- Smooth, reversible expand/collapse animation with the compact pill's centre kept anchored.
- Click-to-toggle, hover-to-expand, and delayed collapse after pointer exit.
- Drag positioning, saved default position, reset-to-top-centre, and persisted size.
- Compact width control (150–420 px) and height control (36–70 px).
- Dark appearance choices (Pure Black, Ember Dark and Ocean Blue) plus Silver Light for the expanded workspace; the compact pill remains dark.
- Per-Monitor-V2 DPI awareness in the application manifest, saved-position clamping to the virtual desktop, and a display-change handler that recovers the window when monitor layouts change.
- Local settings stored outside the installation directory in the current user's LocalAppData folder.

**Implementation status:** Part 1 code is implemented. Final interactive acceptance still requires testing on the target Windows 11 laptop with the actual display scale and monitor arrangement.

## Current modules

- Home dashboard with CPU, RAM, battery, network, daily productivity score and pinned notes.
- Local drag-and-drop File Shelf and Quick Notes with autosave/pinning.
- Clipboard text, link and image history, local image previews, explicit capture enable/pause and clear action. Capture is off by default.
- Full virtual-desktop and selected-region screenshot capture, preview, copy and PNG save.
- Quick Launcher for Start Menu/Desktop shortcuts, paths and URLs.
- Local Notification Center, stopwatch, countdown and 25/5 Pomodoro; local JSON/text persistence uses atomic writes and last-valid backups where applicable.
- Local Calendar events and five-minute reminder notifications.
- Current weather by city via Open-Meteo (internet required).
- Windows media-session metadata, available artwork and playback controls for supported media sessions.
- Optional in-memory audio spectrum visualizer (off by default; audio is not saved).
- Optional local foreground-app screen-time tracking (process names and usage seconds only; 30-day retention).
- Smart battery alerts, native notification-area menu and browser-aware auto-hide.

## Study Mode compatibility

The Study tab launches the original Python Study Mode engine as a separate companion. The original timer, blocker, watchdog, Parent Break, shortcuts, tasks, password workflows and daily records remain owned by that engine. The maintained Notch integration adds a local control bridge and status polling.

The launcher prefers an existing `C:\\LxH_One_SlatePro` installation and does not overwrite its config, timer state, tasks, records or startup settings. Notch settings retain unknown JSON keys across load/save cycles, and CI exercises a same-folder installer upgrade plus preservation of Notch settings, Quick Notes and Study Mode data through uninstall. The localhost bridge publishes metadata only after its listener is ready, authenticates requests, limits payload sizes, and uses per-instance token checks so an older Study process cannot clear a newer process's connection file. On a fresh setup, the Study Engine scripts, offline Python runtime and dependencies are embedded in the app and extracted locally; a separate Python installation and first-run package download are not required. Windows still requests Administrator consent for the Study companion because hosts-file blocking and cleanup require elevated rights. The Notch shell itself runs asInvoker.

## Runtime and installer

- WPF app targets .NET 10.
- The app is published as a self-contained, single-file Windows x64 executable; users do not need a separate .NET runtime.
- Inno Setup produces a per-user installer with Start Menu shortcut, optional desktop shortcut and uninstaller.
- Settings, clipboard items, notes, notifications, calendar events and Study data are stored outside the program directory so reinstalling does not intentionally overwrite user data. Notch-owned settings and list data are written atomically; recoverable JSON files retain the last valid version as a .bak companion.

## Validation

GitHub Actions validates the pinned source archive, applies the maintained source overlay, checks the core Notch XAML and settings, runs dependency-free atomic-storage and localhost Study-bridge integration self-tests, validates the bundled Study Python scripts, builds the WPF app, publishes the self-contained Windows x64 executable, compiles the installer and smoke-tests per-user installation/uninstallation.

Automated CI cannot verify real pointer feel, screen scaling, physical multi-monitor behaviour, media providers, microphone availability or the Study companion's privileged blocking/recovery behaviour. These still need end-to-end checks on the target Windows 11 laptop before calling the build a stable release.

## Privacy

Clipboard capture, screen-time tracking and the audio spectrum visualizer are opt-in. Clipboard history stays on this PC. Screen-time data stores process names and usage seconds only. The audio visualizer processes system output in memory and does not record or save audio. Weather requires internet access; Calendar events are local-only.

This is an original LxH implementation and does not include proprietary third-party source code or artwork.
