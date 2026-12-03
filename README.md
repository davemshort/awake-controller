# Awake Controller

A lightweight Windows tray companion that adds global keyboard shortcuts and AC/battery automation to Microsoft PowerToys Awake.

Version 0.2 adds a dedicated coffee-and-power app icon, status-badged tray icons, a clearer mode menu, and a redesigned settings window.

## Default controls

- `Ctrl+Alt+A`: toggle Awake
- `Ctrl+Alt+S`: toggle **Keep screen on** (and enable Awake if needed)
- `Ctrl+Alt+O`: turn Awake off
- Double-click the tray icon: toggle Awake

The tray icon carries a small status badge: gray when off, blue when the computer is kept awake while the screen may turn off, and green when both the computer and screen are kept awake.

## Power automation

The default automation enables **Keep computer and screen awake** on AC power and turns Awake off on battery. Change these rules from the tray icon's **Settings** command.

Manual changes remain in effect until the next AC/battery transition.

## Run

Launch `dist\AwakeController.exe`. The first launch adds the executable to the current user's Windows startup list. This can be disabled from Settings.

PowerToys 0.95 or later is recommended. Awake Controller uses PowerToys' official `PowerToys.DSC.exe` configuration interface and does not implement its own sleep prevention.

### System requirements

- Windows 10 or Windows 11
- Microsoft PowerToys with `PowerToys.DSC.exe`
- .NET Framework 4.8 or later
- ARM64 or Intel/AMD 64-bit Windows

The executable is compiled as AnyCPU managed code. On Intel/AMD 64-bit Windows it runs as a native 64-bit .NET Framework process; on ARM64 Windows it uses the compatible framework/runtime available on the system.

## Build

Run `build.ps1` from Windows PowerShell. The build uses the .NET Framework C# compiler included with Windows and produces a portable executable in `dist`.

The icon source is `assets\awake-controller-icon.png`; `scripts\make-icon.ps1` generates the multi-size Windows `.ico` file during each build.

## Repository layout

```text
awake-controller/
├── .github/workflows/build.yml   GitHub Actions build
├── assets/                       Source artwork
├── scripts/make-icon.ps1         Multi-size icon generator
├── src/AwakeController.cs        Application source
├── build.ps1                     Local build entry point
├── LICENSE                       MIT license
└── README.md
```

## Build artifacts

The `dist` folder is intentionally ignored. GitHub Actions rebuilds the portable executable on Windows and makes it available as a workflow artifact.

## Files created at runtime

- Settings: `%LOCALAPPDATA%\AwakeController\settings.json`
- Startup entry: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\AwakeController`

## Exit

Right-click the tray icon and select **Exit**. Exiting the companion does not change the current PowerToys Awake state.
