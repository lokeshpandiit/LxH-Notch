# LxH Notch roadmap

## Notch core
- [x] Borderless topmost WPF notch
- [x] Hover expansion, click toggle and draggable positioning
- [x] Theme-aware Living Eyes and customization
- [x] Home, Files, Clipboard, Focus, Notes, Settings and Study navigation
- [x] Local Notes and File Shelf
- [x] Opt-in clipboard text/image history
- [x] Basic CPU/RAM/Battery/Network cards
- [x] Correct Study page sibling layout (not nested under Settings)
- [x] Native Windows notification-area icon: show, hide, start Focus, exit
- [x] Opt-in local foreground-process screen-time capture (process names + seconds, 30-day retention)

## Study integration
- [x] Separate Study tab and companion-process launcher
- [x] Keep the original Python engine out of the WPF rewrite
- [x] Prefer existing C:\LxH_One_SlatePro installation without overwriting user state
- [x] Dedicated Python virtual environment for a fresh bundled install
- [x] Optional current-user startup entry scoped only to Study
- [x] Fix the C# Study watchdog launch compile error
- [ ] Windows end-to-end tests for UAC, hosts-file blocking/restoration, watchdog recovery, F8-F11 and Ctrl+Shift shortcuts, Parent Break, tasks and password exit

## Remaining Notch integrations
- [ ] Windows Media Session controls, album artwork and visualizer
- [ ] Calendar events, reminders and provider sync
- [ ] Weather provider and user location settings
- [ ] Detailed screen-time history, per-app charts and export
- [ ] Disk usage and detailed network throughput
- [ ] QR phone transfer and file converters
- [ ] Full startup/settings UI and installer/upgrade/uninstall
- [ ] Accessibility, performance, multi-monitor and DPI testing

## Validation notes

The Windows CI build verifies the pinned source archive, applies the override layer, checks the original bundled Python scripts, builds the WPF project and publishes a Windows x64 artifact. Actual Study Mode blocking, tray UX, UAC prompts, Windows shortcuts and recovery behavior must still be tested on a Windows 11 PC.
