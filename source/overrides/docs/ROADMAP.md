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
- [x] Screen-time analytics by app and day for 1/7/30-day ranges, with CSV export
- [x] Detailed local disk usage and live network throughput (no usage history stored)
- [x] Smart battery alerts
- [x] Stopwatch and countdown timer
- [x] Pomodoro 25-minute focus / 5-minute break cycle
- [x] Local Calendar events and five-minute reminder notifications
- [x] iCalendar (.ics) file import/export and user-triggered read-only HTTP(S) feed refresh; feed entries stay separate from manual events
- [x] Expand common DAILY/WEEKLY/MONTHLY/YEARLY RRULE patterns with a 100-occurrence and 10-year scan bound
- [x] City-based current weather and seven-day forecast via Open-Meteo (internet required)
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
- [x] Add authenticated settings protocol v2 with a strict allow-list, password redaction and Tk-main-thread dispatch
- [x] Expose Timer/Cycle, Schedule, Websites & Apps, Shortcuts and Appearance settings in the Notch Study page
- [x] Protect unsaved Study editor changes; manual reload confirms before discarding local edits
- [x] Refresh Study settings on bridge reconnect and periodically while the Study page is visible, with a slower Low Resource cadence
- [x] Organize the Notch settings page into Appearance/Personalization, Privacy and Accessibility/Performance sections
- [ ] Target-PC verify live settings synchronisation for every supported Study option and confirm blocker/timer behaviour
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
- [x] Calendar interoperability via iCalendar import/export and manual read-only feed refresh
- [x] Seven-day city forecast, including daily high/low and precipitation chance
- [x] Detailed screen-time dashboard, per-app and per-day bars, and CSV export
- [x] Disk usage and live network throughput summary
- [x] Reduced-motion accessibility option
- [ ] Provider-native calendar account OAuth/two-way sync (Google/Outlook)
- [ ] Advanced RRULE combinations (BYSETPOS, BYWEEKNO, RDATE/EXDATE and ordinal BYDAY)
- [ ] Weather location auto-detect (kept off until an explicit privacy/consent design is added)
- [x] Add Balanced/Low Resource profiles, Reduced Motion and adaptive polling for compact/expanded/hidden states
- [x] Stop opt-in screen-time sampling when disabled and adapt its active interval to the selected performance profile
- [x] Reduce music UI allocations and throttle FFT work in Low Resource mode
- [x] Debounce display-topology notifications and reclamp after returning from tray
- [ ] Full accessibility and CPU/RAM performance review on low-resource and multi-monitor Windows hardware
- [ ] Target-PC visual polish and mixed-DPI acceptance for the reorganized Settings / Study Control Center

## Validation notes

CI is used to verify archive integrity, source overlay application, Python syntax, .NET compilation, iCalendar parser/export regression tests, self-contained publishing, installer compilation and silent install/uninstall. These checks are not proof of interactive Windows behaviour. Study blocking and recovery, screenshot selection, clipboard capture, audio devices, offline voice recognition, timer controls, visual layout and tray removal require manual validation on a Windows 11 PC.
