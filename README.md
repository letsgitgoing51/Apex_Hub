# Apex Hub

One small Windows app for your mouse and audio. Remap mouse buttons, switch sensitivity on the fly, control your headset and microphone, and let profiles change everything automatically when you open a game. No installer, no admin rights and no extra runtime are needed. The whole app is a single file.

*Formerly Apex Mouse Mapper.*

![Apex Hub](docs/screenshot.png)

## Features

**Buttons**
- **Remap six buttons:** right, middle (wheel click), the two side buttons, and wheel tilt left and right.
- **More than 30 actions:** clicks, copy and paste, browser and window shortcuts, media keys, microphone mute, push-to-talk, switching audio output, switching sensitivity, or any custom keyboard shortcut.
- **Live test:** each button lights up on the picture when you press it.

**Speed**
- **Three sensitivity stages,** like the DPI button on a gaming mouse. Click a stage or switch with a mouse button.
- **Enhance pointer precision** (mouse acceleration) on or off.

**Audio**
- **Device switcher:** pick your speakers, headphones and microphone.
- **Volume, mute and live level meters** for each.
- **Per-app volume mixer:** set the volume for each program playing sound.
- **Mic mute and push-to-talk on a mouse button.** The tray icon shows a red dot while the mic is muted.

**Profiles**
- **Default, Work and Gaming** come ready to use, and you can add your own. Each profile stores its button mappings, speed stages, precision setting and audio devices.
- **Auto-switch:** choose the programs that open a profile, for example your games for Gaming. Apex Hub switches when one comes to the front, and switches back when you leave it.

**Device and stats**
- **Mouse details:** name, maker, connection and buttons.
- **Tests:** a polling-rate test, and a DPI test you can run with a ruler, a bank card or an A4 page.
- **Usage stats:** clicks per button, scroll and pointer travel, listening time and top apps, and microphone talk, in-use and muted time, today and all time.

**Everyday use**
- **Runs in the tray:** closing the window keeps it running near the clock.
- **Start with Windows:** optional, from a switch in the app.

## Getting started

1. Download `ApexHub.exe` from the [Releases](../../releases) page, or build it yourself (see below).
2. Run it. Windows SmartScreen may warn you because the file isn't code-signed. Choose **More info → Run anyway**.
3. Pick a profile at the top right, then set up the tabs as you like.

Settings are saved next to the exe in `apex-hub.ini`, and stats in `apex-hub-stats.ini`. Settings from Apex Mouse Mapper are carried over automatically.

## Building from source

Requires Windows 10 or 11 with .NET Framework 4.x, which is already part of Windows. The build uses the C# compiler that ships with Windows, so you don't need Visual Studio.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The app is written to `bin\ApexHub.exe`.

## Good to know

- The left button can't be remapped, so you can never lock yourself out of clicking.
- Remaps don't apply inside programs running as administrator, unless Apex Hub also runs as administrator. This is a Windows security rule.
- A mouse's own DPI button works inside the mouse and is invisible to Windows, so no app can read it. The speed stages are the alternative, and the DPI test measures each hardware stage.
- Push-to-talk keeps the mic muted until you hold the button. The mic is always unmuted when you switch to a profile without push-to-talk, pause remapping, or exit.
- Pointer travel is measured on screen, not on the desk.

## Project structure

```
├── src/
│   ├── App.cs          Window, tray icon, startup and the global mouse hook
│   ├── Engine.cs       Remapping logic and input simulation
│   ├── Profiles.cs     Profiles and the settings file
│   ├── AutoSwitch.cs   Switching profile when an app comes to the front
│   ├── Audio.cs        Windows Core Audio: devices, volume, meters, apps
│   ├── AudioTab.cs     Audio tab, mic mute and push-to-talk
│   ├── Pointer.cs      Pointer speed, mouse details, pop-up
│   ├── Tabs.cs         Speed and Device tabs, polling-rate and DPI tests
│   ├── Stats.cs        Usage statistics and the Stats tab
│   ├── Visuals.cs      Theme, mouse illustration, logo, drop-down list
│   └── AssemblyInfo.cs Version and copyright details
├── assets/app.ico      App icon
├── tools/make-icon.ps1 Regenerates the icon
├── docs/screenshot.png
├── build.ps1           Builds bin\ApexHub.exe
└── LICENSE             MIT License
```

## How it works

A low-level mouse hook (`WH_MOUSE_LL`) sees button presses system-wide and replaces remapped ones through `SendInput`. Input the app generates itself is tagged, so it is never remapped again. Audio uses Windows' Core Audio API (`IMMDeviceEnumerator`, `IAudioEndpointVolume`, `IAudioSessionManager2`). Auto-switching listens for foreground-window changes with `SetWinEventHook`. Pointer speed and precision are Windows' own settings, changed through `SystemParametersInfo`.

## License

Copyright © 2026 Apex Software Solutions (Pty) Ltd.
Released under the [MIT License](LICENSE).
