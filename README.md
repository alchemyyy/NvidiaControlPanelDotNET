# NVIDIA Control Panel .NET

Avalonia 12 / .NET 10 replacement for the NVIDIA Control Panel, talking to the driver
directly through `nvapi64.dll` (`nvapi_QueryInterface` + unmanaged function pointers).

## Pages

- **System information**: driver version/branch, per-GPU temperature, utilization, VRAM (live).
- **Manage 3D settings**: global (Base Profile) and every program profile (DRS): search, edit any
  setting by name or raw hex, per-setting/profile restore, create/delete profiles, add/remove programs.
- **Change resolution**: resolution, refresh rate, orientation (15 s keep/revert confirmation);
  NVIDIA output color format, output color depth (bpc), output dynamic range, default vs NVIDIA color settings.
- **Adjust desktop color**: per display and per channel (All/R/G/B) brightness, contrast, gamma;
  digital vibrance; hue; "Other applications control color settings". Saved to
  `%ProgramData%\NvidiaControlPanelDotNET\display-color.json` and re-applied at sign-in.
- **Developer**: GPU performance counter access (all users vs administrators only;
  `RmProfilingAdminOnly` on each NVIDIA adapter, effective after reboot).
- **Installation**: install/repair/uninstall, see below.

## Installer

`Installation > Install` (or `NvidiaControlPanelDotNET.exe --install`, elevated):

1. Copies the app to `%ProgramFiles%\NvidiaControlPanelDotNET`, adds a Start menu shortcut and an Apps & features entry.
2. Disables and stops `NVDisplay.ContainerLocalSystem` (`NVDisplay.Container.exe`) and registers the
   SYSTEM task `\NvidiaControlPanelDotNET\Suppress NVDisplay.Container` (boot + SCM events 7045/7040,
   so driver updates that re-enable it are undone). Port of `C:\ProgramData\NvContainerBlock`.
3. Redirects the NVIDIA Control Panel:
   - classic `nvcplui.exe`: Image File Execution Options `Debugger`;
   - Store package `NVIDIACorp.NVIDIAControlPanel`: `IPackageDebugSettings` (package activation ignores IFEO).
     This is per user and per package version, so the sign-in task refreshes it.
4. Registers the sign-in task (restore desktop color, refresh Store redirect) and sets
   `GdiIcmGammaRange=256` so large gamma adjustments are accepted.

`--uninstall` reverses all of it and sets the container back to automatic + starts it.

Other switches: `--suppress-container`, `--logon`, `--selftest` (read-only diagnostics).

## Build / publish

```
dotnet build NvidiaControlPanelDotNET.slnx
dotnet publish src/NvidiaControlPanelDotNET -p:PublishProfile=win-x64   # -> artifacts/publish/NvidiaControlPanelDotNET.exe
```

The manifest is `asInvoker` (scheduled tasks need that); UI launches ask for elevation once and
fall back to read-only if UAC is declined.
