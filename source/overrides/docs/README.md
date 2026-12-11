# LxH Notch — Windows 11

LxH Notch is an original C# / WPF desktop productivity hub. Its compact top-centred OLED-dark pill expands on hover and opens the Notch modules.

## Current implementation

- Floating, topmost notch with hover expansion, click-to-toggle and draggable positioning.
- Theme-aware Living Eyes with blink animation, pointer tracking and customization.
- Home, Files, Clipboard, Focus, Notes, Settings and independent Study tabs.
- Local Notes and drag-and-drop File Shelf.
- Clipboard text/image history, off by default and stored locally.
- Basic CPU, RAM, battery and network status.
- Optional local foreground-app screen-time tracking. It stores process names and seconds only, skips the Notch and common Windows shell/lock processes, keeps 30 days and can be cleared from Settings.
- Native Windows notification-area icon: show/hide, start Focus and exit commands.

The Study tab launches the original Python engine as a separate companion process. Its timer, blocker, watchdog, Parent Break, shortcuts, tasks, password-protected exit and daily records remain owned by the Python Study engine.

## Source layout

The baseline source archive is retained in source/archive-parts and checked against a pinned SHA-256 before build. Readable, maintained C# additions and safe patches are stored under source/overrides; Windows CI applies them after extraction. This keeps the original bundled Study engine files unchanged while allowing the Notch code to be reviewed and updated normally.

## Study compatibility safeguards

- The launcher prefers an existing stable installation at C:\LxH_One_SlatePro and leaves its config, timer state, tasks, records and startup settings untouched.
- If no existing installation is found, it installs the bundled engine under the current user's LocalAppData folder and creates a dedicated Python virtual environment.
- Python packages are installed only inside that virtual environment.
- Startup integration is optional and scoped to the current user.
- Private config, passwords, timer state, tasks and study history are not committed to this repository.
- The original study_mode.pyw, blocker.py, watchdog.pyw and watchdog.vbs are not modified by the Notch overlay.

## Build and validation

The GitHub Actions workflow verifies the original archive checksum, applies the maintained overlay, validates the bundled Study Python syntax, restores and builds the .NET 8 WPF project, then publishes Windows x64 and a composed integrated source ZIP. Actual tray interaction, media sessions, UAC, host-file blocking and watchdog recovery still require end-to-end testing on Windows 11.

## Still in development

Windows media-session controls, album art and visualizer; Calendar and reminders; Weather and location settings; a full screen-time history dashboard; disk and network throughput widgets; QR phone transfer; file converters; installer/upgrade/uninstall flow; and multi-monitor/DPI polishing.

## Privacy

Clipboard and screen-time capture are opt-in. Screen-time data is local and contains no window titles, keystrokes, screenshots or page content. Study Mode private data remains on the user's PC.

This is an original LxH implementation; it does not include proprietary Vayli source code, branding or artwork.
