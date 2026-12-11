# Apex Mouse Mapper

A tiny Windows app for giving your mouse buttons new jobs. Pick a button on the picture, choose what it should do, and the change applies straight away. No installer, no admin rights and no extra runtime are needed. The whole app is a single file of about 150 KB.

![Apex Mouse Mapper](docs/screenshot.png)

## Features

- **Remap six buttons:** right, middle (wheel click), the two side buttons, and wheel tilt left and right.
- **More than 25 built-in actions:** clicks, copy and paste, undo and redo, browser back and forward, tabs, Alt+Tab, Task view, Show desktop, Screenshot, and media and volume controls.
- **Custom shortcuts:** choose *Custom shortcut…* and press any key combination.
- **Disable a button** so pressing it does nothing.
- **Live test:** each button lights up on the picture when you press it.
- **Runs in the tray:** closing the window keeps it running near the clock. Right-click the tray icon to pause remapping or exit.
- **Start with Windows:** optional, from a switch in the app.

## Getting started

1. Download `ApexMouseMapper.exe` from the [Releases](../../releases) page, or build it yourself (see below).
2. Run it. Windows SmartScreen may warn you because the file isn't code-signed. Choose **More info → Run anyway**.
3. Click the card beside any button and pick a new action.

Settings are saved in `apex-mouse-mapper.ini` next to the exe.

## Building from source

Requires Windows 10 or 11 with .NET Framework 4.x, which is already part of Windows. The build uses the C# compiler that ships with Windows, so you don't need Visual Studio.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The app is written to `bin\ApexMouseMapper.exe`.

## Good to know

- The left button can't be remapped, so you can never lock yourself out of clicking.
- Remaps don't apply inside programs running as administrator, unless Apex Mouse Mapper is also run as administrator. This is a Windows security rule.
- Shortcuts that use the Windows key can't be recorded as custom shortcuts, because Windows intercepts them. The common ones (Win+Tab, Win+D and Win+Shift+S) are in the built-in list instead.
- Wheel tilt only works on mice that have a tilting wheel.

## Project structure

```
├── src/
│   ├── App.cs          Window, tray icon, settings and the global mouse hook
│   ├── AssemblyInfo.cs Version and copyright details
│   ├── Engine.cs       Remapping logic and input simulation
│   └── Visuals.cs      Theme, mouse illustration and drop-down list
├── assets/app.ico      App icon
├── tools/make-icon.ps1 Regenerates the icon
├── docs/screenshot.png
├── build.ps1           Builds bin\ApexMouseMapper.exe
└── LICENSE             MIT License
```

## How it works

The app installs a low-level mouse hook (`WH_MOUSE_LL`) to see button presses system-wide. Presses on remapped buttons are blocked and replaced with the chosen action through `SendInput`. Input that the app generates itself is tagged, so it is never remapped a second time.

## License

Copyright © 2026 Apex Software Solutions (Pty) Ltd.
Released under the [MIT License](LICENSE).
