# LxH Notch

An original Windows 11 productivity notch for LxH. A compact top-centred pill expands into a modular dashboard with theme-aware Living Eyes.

> Status: active development. This is a functional foundation, not yet a feature-complete release or signed installer.

## Product goals
- Compact OLED-black notch with hover-to-expand interaction.
- Theme-aware vertical Living Eyes with adjustable color, size, spacing, glow, blink rate and gaze motion.
- Modular Home / Files / Clipboard / Tools navigation.
- Clipboard history, drag/drop file shelf, media controls, timers, calendar, weather, screen-time and system statistics.
- Local-first settings and data; network only for opt-in online services.
- No mandatory subscription or account.

## Implemented in this foundation
- WPF borderless always-on-top notch window with compact/expanded states.
- Dark dashboard, quick navigation, local clock.
- Animated blinking Living Eyes with configurable persisted settings model.
- Basic CPU/RAM/battery snapshot.
- Local text clipboard capture/history service.
- Focus countdown service and file shelf UI integration point.
- JSON settings persistence under %LocalAppData%\LxH\Notch.

## Planned / integration work
Media-session controls and album art, image clipboard previews, persistent file shelf, calendar provider, live weather provider, screen-time accounting, richer telemetry, full settings editor, tray menu, startup registration, phone transfer, converter, installer/signing and automated Windows UI tests remain planned.

## Build (Windows 11)
Requires .NET 8 SDK with Windows Desktop/WPF targeting support.

```powershell
dotnet restore .\LxH.Notch.sln
dotnet build .\LxH.Notch.sln -c Release
dotnet run --project .\src\LxH.Notch\LxH.Notch.csproj
```

## Structure
- src/LxH.Notch/Views — WPF presentation.
- src/LxH.Notch/Services — settings, clipboard, system metrics and focus timer.
- src/LxH.Notch/Models — persisted user settings.

## Privacy
Clipboard capture is local and does not upload clipboard content. It can be disabled in settings once the settings editor is connected. Weather/calendar network integrations will be opt-in.

## License
All rights reserved to the repository owner unless a license file is added. Do not copy third-party proprietary source, branding or assets.
