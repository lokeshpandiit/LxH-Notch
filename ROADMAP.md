# LxH Notch development roadmap

## Part 1 — Core Notch UI

- [x] Compact, topmost, OLED-dark WPF notch with Living Eyes and clock
- [x] Smooth reversible hover expansion/collapse with cross-fade and centre anchoring
- [x] Click-to-toggle and delayed collapse after pointer exit
- [x] Drag positioning and persisted default location
- [x] Reset to top-centre and persisted compact width/height
- [x] Resize range: 150–420 px wide and 36–70 px high
- [x] Dark theme variants and Silver Light expanded theme; compact pill stays dark
- [x] Persisted theme, eye and notch preferences
- [x] Editable compact brand label using the original light text styling; clock is independently optional and off by default
- [x] Music activity indicator occupies the original right-side clock slot without changing the centered Eyes column or compact Notch height
- [x] Per-Monitor-V2 DPI awareness declared in the application manifest
- [x] Clamp saved/current position to the virtual desktop and recover after display-layout changes
- [ ] Manual acceptance on target Windows 11 laptop: hover feel, click/drag, all size extremes, restart persistence, DPI scaling and mixed-DPI multi-monitor movement

## Part 2 — Essential Tools

- [x] Clipboard text/link/image history with opt-in capture and local previews
- [x] Drag-and-drop File Shelf
- [x] Quick Notes autosave and pinning
- [x] Full-screen and selected-region screenshot capture with preview/copy/save
- [x] Quick Launcher
- [x] Local Notification Center

## Part 3 — Productivity & System

- [x] CPU/RAM/Battery/Network cards
- [x] Daily Productivity Score from original Study Mode records and task completion
- [x] Optional local screen-time tracking with persisted opt-in setting, dashboard summary, pause/resume and clear-history action (30-day local retention)
- [x] Smart battery alerts
- [x] Stopwatch, countdown and 25/5 Pomodoro
- [x] Local Calendar events and five-minute reminders
- [x] iCalendar (.ics) import/export and user-triggered read-only HTTP(S) feed refresh, isolated from local manual events
- [x] Current weather by city with a seven-day forecast (internet required), cancellable requests and successful-location persistence
- [x] Screen-time analytics for 1/7/30 days, app/day usage charts and CSV export
- [x] Disk usage by ready drive and live per-second network throughput
- [ ] Target-PC manual verification: screen-time consent and clear, battery thresholds, timer completion notifications, calendar reminders, weather offline/close behaviour, and CPU/RAM/battery/network refresh

## Part 4 — Media & Voice

- [x] Windows media-session metadata and playback controls
- [x] Available album artwork
- [x] Optional in-memory audio spectrum visualizer
- [x] Compact always-on music indicator with Windows media-session playback status and timeline progress in the former clock slot
- [x] Default Soft Beat eye response and optional, independently switchable Dance Mode; audio is analysed in memory and only while the enabled feature needs it
- [x] Offline Windows speech-recognition commands when an offline recognizer is installed
- [ ] Target-PC manual verification of media provider compatibility, timeline availability, Soft Beat/Dance feel, audio capture device behaviour and offline speech-recognition language availability

## Part 5 — Study Mode & Final Installer

- [x] Original Python Study Mode kept as a separate companion engine
- [x] Existing `C:\\LxH_One_SlatePro` install is preferred without overwriting user state
- [x] Embedded Study Engine/Python runtime for fresh installs
- [x] Local control bridge and live status polling
- [x] Self-contained .NET 10 Windows x64 executable and per-user installer
- [x] CI install/uninstall smoke test
- [ ] Target-PC end-to-end checks for UAC, hosts-file blocking/restoration, watchdog recovery, shortcuts, Parent Break, tasks, password workflows and timer synchronization
- [ ] In-place upgrade test on the user's existing PC, including settings/data preservation
- [ ] Remove the Study tray recovery icon only after the Notch controls and recovery paths pass manual tests

## Part 6 — Stability & Reliability

- [x] Guard explicit Notch window creation so startup exceptions are logged instead of silently terminating during window construction
- [x] Add dispatcher, process-level and unobserved-task diagnostics at `%LocalAppData%\\LxH Notch\\Logs\\startup.log`
- [x] Defer Browser Auto-Hide during first launch while a browser, Windows shell, Start Menu or installer is handing off foreground focus
- [ ] Verify first launch from Start Menu and desktop while Brave/Chrome/Edge are open
- [ ] Verify browser auto-hide arms only after leaving the initial browser session and still restores the Notch correctly
- [ ] Verify notification-area Show/Hide/Exit behaviour after first launch and after restart
- [ ] If the app still fails on the target laptop, use the startup log to identify the exact failing component before changing other features

## Part 7 — Clipboard & Screenshot Reliability

- [x] Read text and image formats independently so mixed text+image clipboard payloads are not silently reduced to one format
- [x] Support standard bitmap, DIB and registered PNG clipboard representations with a WPF image fallback
- [x] Verify the clipboard sequence before and after delayed rendering; retry busy or changing clipboard snapshots
- [x] Enforce STA clipboard access and retry copying saved items/screenshots while Windows clipboard is busy
- [x] Save clipboard images and screenshots through temporary files before atomic final placement
- [x] Retry failed clipboard-history persistence and defer owned-image cleanup until the updated history is saved
- [x] Validate screenshot bounds and cap capture dimensions to avoid unbounded allocations
- [x] Use physical cursor coordinates for region selection and validate the resulting rectangle against the virtual desktop
- [x] Add capture diagnostics under `%LocalAppData%\\LxH Notch\\Logs\\capture.log` and clipboard diagnostics beside local history
- [ ] Manually verify text-only, image-only and mixed clipboard sources including delayed-rendering apps
- [ ] Verify repeated text does not flood history, copy-back works for both text and images, Clear removes saved images after persistence, and clipboard-busy retry recovers
- [ ] Verify full-screen and region screenshots on each monitor, including negative virtual-screen origins, mixed-DPI layouts, Save PNG, Copy and reopening the saved image

## Part 8 — Live Study Bridge & Settings Integration

- [x] Validate bridge metadata version, loopback host, port, token format/size and owning Python Study process PID before connecting
- [x] Disable HTTP redirects, cookies and proxy use; cap bridge metadata/response sizes and accept only known Study commands
- [x] Validate authenticated status/command response payloads instead of treating any HTTP success as a confirmed command
- [x] Bound timer and Parent Break values received from the companion process before displaying them
- [x] Display live Break, Quick Study, manual pause and Parent Break state in the Notch status area
- [x] Cancel in-flight polling and command requests when the Notch closes; prevent overlapping one-second polls and disable the clicked command during submission
- [x] Publish bridge metadata only after the listener is ready; use unique temporary files and token-matched cleanup so an old instance cannot remove a newer instance's metadata
- [ ] Verify stale metadata is removed after normal shutdown and crash recovery reconnects on the next Study launch
- [ ] Verify each supported command against the original Study callbacks without changing timer cycles, 6 AM reset, F9/F10, blockers, hosts restoration, watchdog, tasks, records or password flows
- [ ] Complete settings audit: ensure all existing Study settings and Notch preferences are exposed, persisted, and applied without rewriting original config/state keys
- [ ] Verify status reconnection after Study Mode restarts and graceful disconnected state when it is closed


## Part 9 — Local Data Integrity & Recovery

- [x] Atomic same-directory writes with disk flush before replacement
- [x] Keep the previous valid version as a .bak file for settings, file shelf, clipboard lists, calendar data, notifications, screen-time data and Quick Notes
- [x] Recover corrupt JSON from the last valid backup and preserve the damaged copy for diagnostics
- [x] Restore recovered backups without overwriting the known-good backup
- [x] Clear clipboard, screen-time and notification history without leaving recoverable backup or quarantined copies
- [x] Apply the additive Study bridge patch through an atomic replacement while preserving the original Study script backup
- [x] Add a dependency-free .NET self-test for atomic writes, backup recovery, quarantine, restore and clear behaviour
- [ ] Target-PC verification: simulate an interrupted save, verify .bak recovery, check the corrupt-file copy, and confirm Clear removes private history and its backup

## Part 10 — Study Bridge Reliability

- [x] Start the authenticated listener and wait until its request loop is ready before publishing metadata
- [x] Use unique metadata temporary files, flush before atomic replace, and remove metadata only when its token still belongs to the exiting process
- [x] Reject malformed/non-object commands, non-string token/action values, oversized bodies and invalid status-provider payloads
- [x] Keep all Study callbacks on Tk's main thread through `app.after`; HTTP worker threads never run UI callbacks directly
- [x] Reject unrelated process IDs, malformed tokens, unexpected bridge actions and oversized metadata/HTTP responses in the Notch client
- [x] Disable HTTP redirects, cookies and proxy use for the localhost authenticated bridge
- [x] Add dependency-free localhost integration tests for authentication, status, command queueing, malformed/oversized requests, provider errors and overlapping Study instances
- [ ] Target-PC verification: restart Study Mode while Notch stays open; verify reconnection, each control callback, Parent Break and status without changing original timer/blocker behaviour

## Part 11 — Settings Compatibility & Upgrade Preservation

- [x] Preserve unknown/future JSON settings keys through load-save cycles using extension data, without changing existing setting names or defaults
- [x] Add regression tests for known settings, nested unknown settings, arrays and future boolean keys
- [x] Verify the Notch bridge action allowlist, original Python callback map and rendered Study buttons remain in sync
- [x] Expand installer CI from fresh install/uninstall to same-folder in-place reinstall and external user-data preservation
- [x] Verify Notch settings, Quick Notes and existing Study Mode state survive installer upgrade and app uninstall
- [ ] Target-PC in-place upgrade check against the user's actual existing installation and settings

## Part 12 — Remaining Integrations & Accessibility

- [x] Add iCalendar file import/export and manual read-only feed refresh without replacing locally created events
- [x] Expand common daily/weekly/monthly/yearly RRULE patterns into bounded local event occurrences
- [x] Add seven-day forecast, daily temperatures and precipitation probability
- [x] Add detailed screen-time application/day summaries and CSV export
- [x] Add disk usage and live network throughput metrics
- [x] Add reduced-motion preference while preserving the animated default
- [ ] Add provider-native Google/Outlook calendar OAuth and bidirectional sync
- [ ] Expand advanced RRULE combinations (BYSETPOS, BYWEEKNO, RDATE/EXDATE and ordinal BYDAY) beyond the currently supported common patterns
- [ ] Complete Settings/Control Center information architecture and audit every Study option without changing original Study config keys
- [ ] Complete low-resource, accessibility, DPI and multi-monitor performance acceptance on target Windows hardware

## Part 13 — Study Settings, Control Center & Performance

- [x] Add authenticated bridge protocol v2 for Study settings snapshots and updates; all settings reads and writes are dispatched to the original Tk main thread
- [x] Audit the actual configurable Study keys: timer durations, Parent Break allowance, reset time, cyclic/schedule mode and schedule slots, six websites/apps lists, supported shortcuts, daily target and timer appearance
- [x] Redact password values and exclude task contents, daily records, timer-state files, hosts data and watchdog state from the settings bridge
- [x] Validate ranges, time formats, non-overlapping schedule slots, list lengths, unique shortcuts and supported keys before saving
- [x] Apply settings through the original Study process, preserving elapsed time in the current normal phase and used Parent Break allowance; completed/Exit Today sessions cannot re-enable blockers
- [x] Add grouped Study settings editors for Timer/Cycle, Websites & Apps, Schedule, Shortcuts, Appearance and Security note in the Study page
- [x] Protect unsaved Study editor changes from automatic refresh and require confirmation before discarding them on manual reload
- [x] Refresh Study settings after bridge reconnection and periodically while the Study Control Center is open; use slower refresh cadence in Low Resource mode
- [x] Organize Accessibility & Performance settings with Reduced Motion and Balanced/Low Resource profiles
- [x] Adapt CPU/RAM, media, Study status, system detail, screen-time and clipboard polling for expanded, compact and hidden states
- [x] Keep the screen-time sampler stopped when opt-in tracking is disabled and align active sampling with the selected performance profile
- [x] Reduce music UI allocations and lower audio FFT frequency in Low Resource mode
- [x] Debounce monitor topology changes and re-clamp the Notch when it returns from tray
- [ ] Target-PC validation of each Study settings field, blocker application, timer preservation, Parent Break allowance and password/exit workflows
- [ ] Measure CPU/RAM and verify mixed-DPI monitor attach/remove behaviour on the target Windows 11 laptop

## Release gate

Parts 1–13 have substantial implementation in the working branch. Calendar feed sync is manual/read-only iCalendar, common daily/weekly/monthly/yearly recurrence rules expand within a bounded window, advanced RRULE combinations remain unsupported, and provider-native two-way account sync is not yet implemented. The current calendar implementation expands common DAILY/WEEKLY/MONTHLY/YEARLY recurrence rules with a 100-occurrence and ten-year scan bound. Advanced BYSETPOS, BYWEEKNO, RDATE/EXDATE and ordinal BYDAY combinations remain unsupported. Stable release remains gated on target-PC manual checks and Study Mode end-to-end compatibility tests. CI success proves build/package and smoke-test success; it does not prove interactive behaviour on every Windows display or device.
