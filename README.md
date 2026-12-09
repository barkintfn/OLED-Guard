# OLED Guard

A lightweight Windows tray utility that reduces burn-in risk on OLED monitors without getting in your way.

OLED panels age fastest where the same bright pixels stay on screen for hours. On a desktop that means the taskbar, and an idle screen left on while you are away. OLED Guard handles both, and leaves everything else to the monitor's own OLED care features.

## Features

**Taskbar hiding on the OLED monitor only**
- Hides the taskbar on the primary (OLED) monitor and shows it instantly when the cursor touches the bottom edge. No slide animation, no delay.
- Taskbars on other monitors are left untouched.
- Does not use Windows' global auto-hide and never changes the work area, so maximized windows do not resize or flicker.
- Optional show and hide delays, and no reveal over fullscreen apps.
- Recovers automatically after lock/unlock, sleep, display changes and Explorer restarts.

**Idle blackout**
- After a chosen idle time, covers the monitors with pure black instead of turning them off. On OLED, black pixels are fully off, so the panel rests exactly as if it were off.
- The monitors never lose the signal: no display re-detection on wake in multi-monitor setups, and USB devices or audio connected through the monitor stay connected (no dropped voice chat).
- Any mouse or keyboard input removes the overlay instantly. The cursor is hidden while it is shown.
- Skipped while video is playing (any app that asks Windows to keep the display on) and, optionally, while a fullscreen app is in front.
- Optional real monitor-off after a longer period, so the monitors can still reach standby when you leave.

**Pixel Clean reminder**
- Counts active screen time and reminds you after 4 hours so the monitor's Pixel Clean cycle can run.

## Requirements

- Windows 10 or 11
- .NET 8 Desktop Runtime

## Build

Requires the .NET 8 SDK.

```
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

The executable is written to `publish\OledGuard.exe`.

## Usage

Run `OledGuard.exe`. Everything is controlled from the tray icon menu:

| Menu item | What it does |
| --- | --- |
| Hide taskbar on OLED | Turns taskbar hiding on or off (double-click the tray icon does the same) |
| Show delay / Hide delay | Delay before the taskbar appears or hides |
| Do not show over fullscreen apps | Keeps the taskbar hidden while a fullscreen app is in front |
| Idle blackout | Idle timeout, all monitors or OLED only, fullscreen skip, monitor-off timeout, test button |
| Pixel Clean reminder | Usage counter and reminder |
| Start with Windows | Adds or removes the startup entry |

When using Idle blackout, set Windows' "Turn off my screen after" to Never, or to a long time such as 30 minutes so Windows only turns the monitors off when you are away.

Settings are stored in `%AppData%\OledGuard\settings.json`.

## Project structure

| File | Responsibility |
| --- | --- |
| `TaskbarController.cs` | Taskbar hide/reveal state machine, recovery watchdog |
| `MouseHook.cs` | Low-level mouse hook for instant edge detection |
| `IdleBlackout.cs` | Idle black overlay that replaces Windows' display-off timeout |
| `ShellEventWindow.cs` | Explorer restart, session unlock, display change, resume and display power events |
| `UsageTracker.cs` | Active usage counter for the Pixel Clean reminder |
| `AppSettings.cs` | JSON settings |
| `StartupManager.cs` | Start with Windows (HKCU Run key) |
| `TrayContext.cs` | Tray icon, menu and main update loop |
| `Native.cs` | Win32 interop |

## License

Copyright (C) 2026 Barkın Tufan

This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License v3.0. See [LICENSE](LICENSE) for the full text.
