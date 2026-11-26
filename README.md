# NvidiaControlPanelDotNET

A fast, open replacement for the NVIDIA Control Panel, written in C# with Avalonia 12 on .NET 10.
It talks to the driver directly through NVAPI (`nvapi64.dll`), so it needs neither the Store
"NVIDIA Control Panel" app nor the `NVDisplay.Container.exe` service, and it can switch that
service off permanently.

## Download

Grab the latest release from [Releases](https://github.com/alchemyyy/NvidiaControlPanelDotNET/releases/latest):

| Asset | Use |
| --- | --- |
| `Installer_NvidiaControlPanelDotNET_<n>.exe` | Run it: it asks for elevation, opens on **Installation** and installs. |
| `NvidiaControlPanelDotNET_<n>.zip` | Portable: the same self-contained exe plus README and licences. |

Both are self-contained single-file x64 executables; no .NET runtime is required. Windows 10/11 and an NVIDIA driver are required.

## Features

| Page | What it does |
| --- | --- |
| System information | Driver version and branch; per GPU: temperature, graphics/memory/video utilization, VRAM use (live). |
| Manage 3D settings | Global (Base Profile) and every program profile in the driver database: search profiles, edit any setting by name or raw hex value, restore one setting or a whole profile, create/delete profiles, add/remove programs, and "Add program" that reuses the profile the driver already maps to an `.exe`. Settings are grouped and named using NVIDIA Profile Inspector's curated catalogue; undocumented driver settings are one checkbox away. |
| Change resolution | Resolution, refresh rate and orientation with a 15-second keep/revert prompt; default vs NVIDIA output color settings: output color format (RGB / YCbCr 4:2:2 / 4:4:4 / 4:2:0), output color depth (6–16 bpc), output dynamic range (Full / Limited). |
| Adjust desktop color | Per display and per channel (All / Red / Green / Blue): brightness, contrast, gamma; digital vibrance (0–100%) and hue; "Other applications control color settings". Settings are saved and re-applied at every sign-in. |
| Developer | Allow GPU performance counter access to all users, or administrators only (takes effect after a reboot). |
| Installation | Install / repair / uninstall, live state of the redirect, tasks and the container service. |

## What installing does

1. Copies the exe to `%ProgramFiles%\NvidiaControlPanelDotNET`, adds a Start menu shortcut and an Apps & features entry.
2. Disables and stops `NVDisplay.ContainerLocalSystem` (`NVDisplay.Container.exe`) through the service manager,
   and registers a SYSTEM scheduled task that does it again at boot and whenever a service is installed or
   reconfigured (Service Control Manager events 7045/7040), so driver updates cannot bring it back.
3. Sends every launch of the NVIDIA Control Panel to this app:
   - classic `nvcplui.exe`: Image File Execution Options `Debugger`;
   - Store package `NVIDIACorp.NVIDIAControlPanel`: `IPackageDebugSettings`, because package activation
     ignores IFEO. That registration is per user and per package version, so it is refreshed at sign-in.
4. Registers a sign-in task that re-applies desktop color settings and refreshes the Store redirect, and sets
   `GdiIcmGammaRange = 256` so Windows accepts large gamma adjustments.

Uninstall (from the app, Apps & features, or `--uninstall`) reverses all of it and turns the container service back on.
Desktop color settings live in `%ProgramData%\NvidiaControlPanelDotNET\display-color.json` and are kept.

## Command line

| Switch | Effect |
| --- | --- |
| `--install` / `--uninstall` | Install or uninstall without the UI (elevated). |
| `--suppress-container` | Disable and stop `NVDisplay.Container` once (what the SYSTEM task runs). |
| `--logon` | Re-apply desktop color and refresh the Store redirect (what the sign-in task runs). |
| `--selftest` | Read-only NVAPI diagnostics: driver, GPUs, displays, color data, profiles. |

The app manifest is `asInvoker` so the scheduled tasks can start it; interactive launches ask for elevation once,
because the driver rejects profile and color writes from unelevated processes. Declining UAC leaves it read-only.

## Building

```
dotnet build NvidiaControlPanelDotNET.slnx
dotnet publish src/NvidiaControlPanelDotNET -p:PublishProfile=win-x64   # -> artifacts/publish/NvidiaControlPanelDotNET.exe
```

## Releases

`.github/workflows/publish.yml` (manual dispatch) builds the self-contained exe on `windows-latest`, packages
`NvidiaControlPanelDotNET_<n>.zip` and `Installer_NvidiaControlPanelDotNET_<n>.exe`, and creates the
`NvidiaControlPanelDotNET_<n>` release with a version table and the commits since the previous release.
`<n>` defaults to the previous release + 1. `.github/workflows/debug.yml` builds Debug on every push and pull request.

## Credits

Setting names, groups and value labels come from [NVIDIA Profile Inspector](https://github.com/Orbmu2k/nvidiaProfileInspector)
(MIT); see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Not affiliated with NVIDIA.
