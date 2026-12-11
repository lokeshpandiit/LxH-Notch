# LxH Notch roadmap

## Notch core
- [x] Borderless topmost WPF notch
- [x] Hover expansion and click toggle
- [x] Theme-aware Living Eyes and customization
- [x] Home, Files, Clipboard, Focus, Notes, Settings navigation
- [x] Local Notes
- [x] Opt-in clipboard text/image history
- [x] File Shelf drag-in / drag-out
- [x] Basic CPU/RAM/Battery/Network cards

## Study integration
- [x] Separate Study tab
- [x] Companion-process launcher, not an in-process rewrite
- [x] Preserve original Study engine scripts byte-for-byte
- [x] Prefer existing C:\LxH_One_SlatePro installation without overwriting state
- [x] Dedicated Python venv for fresh bundled install
- [x] Optional current-user startup entry scoped to Study
- [ ] Windows end-to-end tests for UAC, hosts-file blocking/restoration, watchdog/task scheduler, tray, F9/F10, Parent Break, and password exit

## Remaining Notch integrations
- [ ] Windows Media Session controls, album artwork and visualizer
- [ ] Calendar provider sync and reminders
- [ ] Weather provider and location settings
- [ ] Full opt-in app-by-app screen-time tracking
- [ ] Disk usage and detailed network throughput widgets
- [ ] QR phone transfer and file converters
- [ ] System tray and full startup controls
- [ ] Installer, upgrade/uninstall, accessibility and performance testing
- [ ] Multi-monitor and DPI-aware placement polish

## Validation notes

The Windows CI build verifies archive integrity, Python syntax, and .NET compilation. Actual Study Mode blocking, watchdog recovery, UAC prompts, Windows shortcuts and system tray need end-to-end verification on the target Windows 11 PC.
