# LxH Notch roadmap

## Notch core and controls
- [x] Borderless topmost compact WPF notch
- [x] Hover expansion, click toggle, drag positioning and browser-aware hide behaviour
- [x] Resize width/height, save/reset position, show/hide clock and persist preferences
- [x] Living Eyes customization and blink animation
- [x] Dark and Light palette integration
- [x] Home, Files, Clipboard, Focus, Notes, Settings and Study navigation
- [x] Compact navigation wraps at narrow expanded-window widths
- [ ] Target-PC checks for multi-monitor, DPI, browser overlap and hover animation

## Productivity modules
- [x] File Shelf and local Quick Notes with autosave/pinning
- [x] Clipboard text/link/image history, explicit capture toggle, local thumbnails and clear action
- [x] Full-screen and region screenshot capture, preview, copy and PNG save
- [x] Quick Launcher for Start Menu/Desktop shortcuts, paths and URLs
- [x] Local Notification Center
- [x] Daily Productivity Score from original Study records and task completion
- [x] Optional local process screen-time tracking (30-day retention)
- [x] Smart battery alerts
- [x] Stopwatch and countdown timer
- [x] Pomodoro 25-minute focus / 5-minute break cycle
- [x] Local Calendar events and five-minute reminder notifications
- [x] City-based current weather via Open-Meteo (internet required)
- [x] Windows media-session metadata, album art and playback controls
- [x] Optional in-memory system-output spectrum visualizer (off by default)
- [ ] Target-PC manual verification for clipboard, screenshot, media provider compatibility, microphone/speech recognizer and visualizer device behaviour

## Offline voice commands
- [x] Push-to-listen command grammar using Windows' installed offline speech recognition engine
- [x] Route commands to Study controls and Notch modules
- [ ] Confirm installed offline speech recognition language availability on the target PC; no cloud speech fallback is used

## Study integration
- [x] Preserve the original Python engine separately from the WPF rewrite
- [x] Prefer existing `C:\\LxH_One_SlatePro` installation without overwriting user state
- [x] Bundle Study Engine scripts, offline Python runtime and packages inside the app as an embedded resource
- [x] Extract the embedded Study bundle locally without first-run Python or pip downloads
- [x] Local control bridge and status polling in the Notch
- [ ] Target-PC end-to-end tests for UAC, hosts-file blocking/restoration, watchdog recovery, F8-F11 and Ctrl+Shift shortcuts, Parent Break, task actions and password-protected Reset/Exit
- [ ] Confirm live settings synchronisation for each configurable Study option without restarting the app
- [ ] Remove the Study tray icon only after all Notch controls and recovery paths pass manual tests

## Settings compatibility & upgrade preservation
- [x] Preserve unknown JSON settings keys so a newer setting survives an older build's load/save cycle
- [x] CI checks parity between Study control buttons, bridge allowlist and original Study callbacks
- [x] CI performs fresh install, same-folder in-place upgrade, user-data preservation and uninstall preservation checks
- [ ] Test an upgrade on the user's actual Windows 11 installation before stable release

## Packaging and delivery
- [x] .NET 10 self-contained single-file Windows x64 publish
- [x] Embed offline Python runtime and Study Engine in the EXE
- [x] Per-user Inno Setup installer with shortcuts and uninstaller
- [x] CI smoke-test per-user install/uninstall, same-folder in-place upgrade, and user-data preservation after uninstall
- [ ] Target-PC clean-install and in-place upgrade test against the user's actual existing installation
- [ ] Verify all optional features on Windows 11 hardware before promoting the draft PR to stable

## Remaining integrations / polish
- [ ] Calendar provider sync (current Calendar is local-only)
- [ ] Weather forecast and optional weather location auto-detect
- [ ] Detailed screen-time dashboard, per-app charts and export
- [ ] Disk usage and detailed network throughput
- [ ] Accessibility and performance review, including low-resource and multi-monitor systems
- [ ] Full Settings/Control Center organization and advanced UI polish

## Validation notes

CI is used to verify archive integrity, source overlay application, Python syntax, .NET compilation, self-contained publishing, installer compilation and silent install/uninstall. These checks are not proof of interactive Windows behaviour. Study blocking and recovery, screenshot selection, clipboard capture, audio devices, offline voice recognition, timer controls, visual layout and tray removal require manual validation on a Windows 11 PC.
