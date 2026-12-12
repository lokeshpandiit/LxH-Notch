# LxH Notch roadmap

## Notch core
- [x] Borderless topmost WPF notch
- [x] Hover expansion, click toggle and draggable positioning
- [x] Theme-aware Living Eyes and customization
- [x] Home, Files, Clipboard, Focus, Notes, Settings and Study navigation
- [x] Local Notes and File Shelf
- [ ] Clipboard reliability verification (mixed text+image formats, delayed rendering, copy/paste and persistence) — capture logic hardened; CI + Windows manual validation pending
- [x] Opt-in clipboard text/image history
- [x] Basic CPU/RAM/Battery/Network cards
- [x] Correct Study page sibling layout (not nested under Settings)
- [x] Native Windows notification-area icon: show, hide, start Focus, exit
- [x] Opt-in local foreground-process screen-time capture (process names + seconds, 30-day retention)
- [x] Auto-hide the floating Notch over supported browser windows to keep tab controls clickable

## Study integration
- [x] Separate Study tab and companion-process launcher
- [x] Keep the original Python engine out of the WPF rewrite
- [x] Prefer existing C:\LxH_One_SlatePro installation without overwriting user state
- [x] Dedicated Python virtual environment for a fresh bundled install
- [x] Optional current-user startup entry scoped only to Study
- [x] Fix the C# Study watchdog launch compile error
- [ ] Windows end-to-end tests for UAC, hosts-file blocking/restoration, watchdog recovery, F8-F11 and Ctrl+Shift shortcuts, Parent Break, tasks and password exit

## Packaging and delivery
- [x] Upgrade WPF project to .NET 10 LTS
- [x] Self-contained single-file Windows x64 app (no separately installed .NET runtime)
- [x] Single-executable per-user installer with Start menu shortcut, optional desktop shortcut and uninstaller
- [x] CI smoke-test the install and uninstall paths
- [ ] Manual Windows 11 in-place upgrade and user-data preservation test

## Agreed next integrations
- [ ] Offline voice commands (Windows offline speech engine; verify language-pack availability)
- [ ] Quick Launcher polish and keyboard-first navigation
- [ ] Daily Productivity Score with clear calculation and live refresh
- [ ] Quick Notes autosave, pinning and recovery
- [ ] Notification Center with permission-aware local history
- [ ] Smart Battery Alerts with configurable thresholds and quiet hours
- [ ] Dark + Light theme option across all Notch surfaces
- [ ] Live Study control bridge: timer/state synchronization and safe live settings apply
- [ ] Remove Study tray icon only after Notch controls and recovery pass manual tests

## Remaining Notch integrations
- [ ] Windows Media Session controls, album artwork and visualizer
- [ ] Calendar events, reminders and provider sync
- [ ] Weather provider and user location settings
- [ ] Detailed screen-time history, per-app charts and export
- [ ] Disk usage and detailed network throughput
- [ ] QR phone transfer and file converters
- [ ] Full startup/settings UI
- [ ] Single-EXE Study deployment: bundle Python runtime and all Study dependencies; eliminate first-run package downloads
- [ ] Accessibility, performance, multi-monitor and DPI testing

## Validation notes

Windows CI verifies the pinned source archive, applies the maintained overlay, checks the original bundled Python scripts, builds on .NET 10, publishes the self-contained x64 app, compiles the installer, and installs/uninstalls it silently in a smoke test. Actual Study Mode blocking, tray UX, UAC prompts, Windows shortcuts and recovery behavior must still be tested on a Windows 11 PC. The current self-contained EXE bundles the .NET app runtime, but the fresh Study companion setup still prepares a Python environment; therefore the strict one-EXE/no-extra-download target is not yet met.
