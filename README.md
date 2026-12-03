# Awake Controller

A lightweight Windows tray companion that adds global keyboard shortcuts and AC/battery automation to Microsoft PowerToys Awake.

## Download and run

1. Install Microsoft PowerToys and enable **Awake** in PowerToys Settings.
2. Open the [latest GitHub release](https://github.com/davemshort/awake-controller/releases/latest) and download `AwakeController.exe` from **Assets**. The same executable works on Windows x64 and ARM64.
3. Move the executable to a folder where you want to keep it, then double-click it. Awake Controller runs from the notification area as a portable app.

On first launch, Awake Controller adds itself to your Windows startup list by default. To change that, right-click its tray icon and open **Settings**.

![Awake Controller settings showing AC and battery rules, startup and notification options, and global shortcuts](assets/settings-screenshot.png)

## Default controls

- `Ctrl+Alt+A`: toggle Awake
- `Ctrl+Alt+S`: toggle **Keep screen on** (and enable Awake if needed)
- `Ctrl+Alt+O`: turn Awake off
- Double-click the tray icon: toggle Awake

The tray icon carries a small status badge: gray when off, blue when the computer is kept awake while the screen may turn off, and green when both the computer and screen are kept awake.

## Power automation

The default automation enables **Keep computer and screen awake** on AC power and turns Awake off on battery. Change these rules from the tray icon's **Settings** command.

Manual changes remain in effect until the next AC/battery transition.

## System requirements

- Windows 10 or Windows 11
- Microsoft PowerToys with `PowerToys.DSC.exe`
- .NET Framework 4.8 or later
- ARM64 or Intel/AMD 64-bit Windows

The executable is compiled as AnyCPU managed code. On Intel/AMD 64-bit Windows it runs as a native 64-bit .NET Framework process; on ARM64 Windows it uses the compatible framework/runtime available on the system.

## Build from source

From the repository folder, run `.\build.ps1` in Windows PowerShell. The build uses the Windows .NET Framework C# compiler. Launch the resulting `dist\AwakeController.exe`.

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

Git ignores the generated `dist` folder. GitHub Actions builds the portable executable and smoke-tests it on x64 and ARM64. Version tags publish it as a release asset after both checks pass.

## Files created at runtime

- Settings: `%LOCALAPPDATA%\AwakeController\settings.json`
- Startup entry: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\AwakeController`

## Exit

Right-click the tray icon and select **Exit**. Exiting the companion does not change the current PowerToys Awake state.
