using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using NvidiaControlPanelDotNET.Native;
using NvidiaControlPanelDotNET.Services;

namespace NvidiaControlPanelDotNET;

internal static class Program
{
    /// <summary>True when started as the release's Installer_*.exe.</summary>
    public static bool IsInstallerLaunch { get; } =
        Path.GetFileName(Environment.ProcessPath ?? string.Empty).StartsWith("Installer_", StringComparison.OrdinalIgnoreCase);

    [STAThread]
    public static int Main(string[] args)
    {
        switch (args)
        {
            case ["--selftest"]:
                return SelfTest();
            case ["--install"]:
                return Cli(() => Installer.Install(Console.WriteLine));
            case ["--uninstall"]:
                return Cli(() => Installer.Uninstall(Console.WriteLine));
            case ["--suppress-container"]:
                return Cli(() => Installer.SuppressContainer().ForEach(Console.WriteLine));
            case ["--logon"]:
                return Cli(() =>
                {
                    DisplayColorStore.RestoreAll().ForEach(Console.WriteLine);
                    if (File.Exists(Installer.InstalledExe))
                        PackageRedirect.Enable(Installer.InstalledExe).ForEach(Console.WriteLine);
                });
            case [PackageRedirect.Argument, ..]:
                // Launched as the Store NVIDIA Control Panel's "debugger": drop the suspended app, open ours.
                PackageRedirect.TerminateSuspendedApp(args);
                args = [];
                break;
        }

        // Anything else is a UI launch, including "--redirected <nvcplui.exe path> ..." from the IFEO hook.
        if (!Environment.IsPrivilegedProcess && TryRelaunchElevated(args)) return 0;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>Driver profile writes need elevation; ask once, and fall back to read-only if UAC is declined.</summary>
    private static bool TryRelaunchElevated(string[] args)
    {
        var psi = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            Process.Start(psi);
            return true;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    private static int Cli(Action action)
    {
        try
        {
            action();
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

    /// <summary>Read-only NVAPI smoke test: prints what the UI would load, writes nothing.</summary>
    private static int SelfTest()
    {
        if (!NvApi.IsAvailable)
        {
            Console.WriteLine(NvApi.LoadError);
            return 1;
        }

        var (version, branch) = NvApi.GetDriverVersion();
        Console.WriteLine($"Driver {version / 100}.{version % 100:D2} ({branch})");
        foreach (var gpu in NvApi.EnumPhysicalGpus())
        {
            var mem = NvApi.GetMemoryInfo(gpu);
            Console.WriteLine($"GPU {NvApi.GetGpuName(gpu)}: temp={NvApi.GetGpuTemperature(gpu)} util={NvApi.GetUtilization(gpu)} vram={mem?.DedicatedVideoMemory / 1024} MB");
        }

        foreach (var (handle, name) in NvApi.EnumDisplays())
        {
            var dvc = NvApi.GetDigitalVibrance(handle);
            var hue = NvApi.GetHue(handle);
            var color = NvApi.GetDisplayId(name) is { } id ? NvApi.GetColorData(id) : null;
            var (mode, orientation) = Win32Display.GetCurrent(name);
            Console.WriteLine($"Display {name}: {mode.Width}x{mode.Height}@{mode.Frequency} rot={orientation} modes={Win32Display.EnumModes(name).Count} " +
                $"DVC={dvc?.CurrentLevel} [{dvc?.MinLevel}..{dvc?.MaxLevel} def {dvc?.DefaultLevel}] hue={hue?.CurrentAngle} " +
                $"color={color?.ColorFormat}/{color?.Bpc}/{color?.DynamicRange}/{color?.SelectionPolicy}/depth{color?.DesktopDepth}");
        }

        var catalog = SettingCatalog.Load();
        Console.WriteLine($"Settings: {catalog.Count} total, {catalog.Count(c => c.IsDocumented)} documented");

        using var drs = new DrsSession();
        var baseProfile = drs.GetBaseProfile();
        var profiles = drs.EnumProfiles();
        Console.WriteLine($"Base profile: {drs.GetProfileInfo(baseProfile).Name}; {profiles.Count} profiles");
        var user = 0;
        foreach (var def in catalog)
        {
            var s = drs.GetSetting(baseProfile, def.Id);
            if (s is { Location: NvdrsSettingLocation.Current, IsCurrentPredefined: false })
            {
                user++;
                Console.WriteLine($"  global override: {def.Name} = {def.FormatValue(s.Dword)}");
            }
        }

        Console.WriteLine($"Global user overrides: {user}");
        var withApps = profiles.First(p => p.NumApps > 0);
        Console.WriteLine($"Sample profile {withApps.Name}: {string.Join(", ", drs.GetApplications(withApps.Handle).Take(5))}");
        Console.WriteLine($"Profile for steam.exe: {(drs.FindProfileForApplication("steam.exe") is var h and not 0 ? drs.GetProfileInfo(h).Name : "none")}");
        return 0;
    }
}
