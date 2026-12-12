# LxH Notch — Windows 11

LxH Notch is a compact, top-centred Windows productivity hub. The small dark pill expands on hover, keeps the Living Eyes branding visible, and opens the app's modules without replacing the original LxH Study Mode engine.

## Notch and personalization

- Compact floating notch with smooth hover expansion, click-to-toggle and browser-aware hide behaviour.
- Resize width/height, drag to a preferred screen position, save the default position, reset it, and independently show or hide the clock.
- Saved appearance and position settings are restored when the app restarts.
- An optional Reduced Motion setting disables hover expansion animations; smooth transitions remain the default.
- Dark and Light appearance modes, Living Eyes customization and blink animation.

## Productivity modules

- Home dashboard with CPU, RAM, battery, network, daily productivity score and pinned notes.
- File Shelf with drag-and-drop local files.
- Clipboard history for text, links and copied images, with local image thumbnails. Capture is opt-in, can be paused from the Clipboard page, and can be cleared.
- Screenshot capture for the full virtual desktop or a selected region, with preview, copy-to-clipboard and PNG save.
- Quick Launcher for Start Menu/Desktop shortcuts, local paths and websites.
- Quick Notes with automatic local saving and optional pinning on Home.
- Local Notification Center for app alerts and reminders.
- Stopwatch, countdown and 25/5 Pomodoro focus/break cycle.
- Local Calendar events and reminders. Events are stored on this PC and reminders appear in the Notification Center.
- Calendar interoperability: import/export `.ics` files and manually refresh a read-only HTTP(S) iCalendar feed. Synced feed events are kept separate from local events. Common DAILY/WEEKLY/MONTHLY/YEARLY recurrence rules are expanded into local event entries with a 100-occurrence and 10-year scan bound. Advanced RRULE combinations such as BYSETPOS, BYWEEKNO, RDATE/EXDATE and ordinal BYDAY are not expanded. Google/Outlook account OAuth and two-way sync are not included.
- Current Weather by city using Open-Meteo, including a seven-day forecast with daily high/low and precipitation chance. Weather lookup requires an internet connection.
- Windows Media Session controls for the current supported media session, including title, artist, album, available artwork and Play/Pause/Previous/Next.
- Optional live audio spectrum visualizer. It is OFF by default and processes system output in memory; LxH does not save or record the audio.
- Optional local foreground-app screen-time tracking. It records process names and usage seconds only, keeps 30 days and can be disabled or cleared. The Settings view includes 1/7/30-day app/day usage bars and CSV export.
- Disk usage by ready local drive and live network throughput/cumulative session counters. These metrics are read locally and are not persisted.
- Smart battery alerts.

## Study Mode compatibility

The Study tab launches the original Python Study Mode engine as a companion. The original study timer, blocker, watchdog, Parent Break, shortcuts, tasks, password workflows and daily records remain owned by that engine. The maintained Notch integration adds an authenticated local control bridge and status polling. Protocol v2 provides an allow-listed settings snapshot/update path dispatched on the original Tk main thread. The Notch can edit Timer/Cycle, reset time, schedule slots, approved websites/apps lists, supported shortcuts, daily target and timer appearance. Settings refresh when the bridge reconnects and periodically while the Study page is open; unsaved editor changes are protected and manual reload confirms before discarding them. Passwords are redacted and task contents, daily records, timer-state files, hosts data and watchdog state are not exposed. Settings updates are validated by the original Study process and preserve elapsed time in the current normal phase and already-used Parent Break allowance. Existing Study processes are not forcibly restarted; the updated bridge becomes active on the next normal Study launch.

The launcher prefers an existing `C:\\LxH_One_SlatePro` installation and leaves its config, timer state, tasks, records and startup settings untouched. If no existing installation is found, the executable contains an embedded Study Engine bundle and offline Python runtime; first-time preparation extracts these locally and does not need a separate Python installation or package download. Windows still asks for Administrator consent for the Study companion because hosts-file blocking and cleanup require elevation. The Notch shell itself runs asInvoker.

## Runtime and packaging

- WPF app targets .NET 10 and publishes as a self-contained, single-file Windows x64 executable. The .NET runtime is bundled.
- The Study Engine archive and its Python runtime are embedded resources inside the app executable and extracted to the per-user app data folder when first prepared.
- Inno Setup produces a single per-user installer executable with Start Menu shortcut, optional desktop shortcut and uninstaller.
- Settings, clipboard items, notes, notifications, calendar events and Study data are stored outside the program directory so reinstalling the app does not intentionally overwrite user data.

Settings is grouped into Appearance/Personalization, Privacy and Accessibility/Performance sections, with Reduced Motion and Balanced/Low Resource profiles. Low Resource reduces background polling and audio FFT frequency; explicitly enabled screen-time tracking uses a slower sampling cadence and stops entirely when disabled. Display-change events are debounced and the Notch is re-clamped when it returns from the tray.\n\nOffline voice commands use Windows' installed offline speech recognizer when available. Depending on the Windows language configuration, the user may need to add an offline Speech recognition language in Windows Settings. LxH does not send microphone audio to a cloud service.

## Build and validation

GitHub Actions assembles and verifies the pinned source archive, applies the maintained overlay, builds and embeds the Study runtime, validates the Study Python scripts, tests atomic storage, Study bridge authentication/settings updates, Study settings validation, and iCalendar parsing/export, restores and builds the WPF project, publishes the self-contained single-file executable, compiles the installer and smoke-tests per-user install/uninstall.

CI cannot replace interactive testing on the target Windows 11 laptop. Before removing the Study tray recovery icon or treating the app as a stable release, manually verify clipboard capture and previews, screenshot selection/copy/save, media session controls and visualizer, offline speech recognition, notch dragging/resizing on the actual display, Study UAC, hosts-file blocking/restoration, watchdog recovery, all shortcuts, Parent Break, tasks, password workflows, live Study settings synchronization and upgrade/data preservation. Manual performance measurements and mixed-DPI behaviour still require the target Windows 11 laptop. The PR remains a draft until those tests pass.

## Privacy

Clipboard capture, screen-time tracking and the audio spectrum visualizer are opt-in. Clipboard history stays on this PC. Screen-time data stores process names and usage seconds only. The audio visualizer does not save audio. Weather needs internet access. Calendar entries remain local unless the user imports an .ics file or presses Sync for a read-only HTTP(S) feed; LxH does not upload calendar data.

This is an original LxH implementation and does not include proprietary third-party source code or artwork.
