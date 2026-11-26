using System.Diagnostics;
using System.Security;
using System.ServiceProcess;
using Microsoft.Win32;

namespace NvidiaControlPanelDotNET.Services;

public sealed record InstallState(
    bool FilesInstalled,
    bool SuppressTask,
    bool ColorTask,
    bool Redirect,
    string ContainerStartMode,
    int ContainerProcesses)
{
    public bool IsInstalled => FilesInstalled && SuppressTask && Redirect;
}

/// <summary>
/// Machine-wide install: copies the app to Program Files, keeps NVDisplay.Container disabled
/// (port of NvContainerBlock), routes nvcplui.exe launches here through IFEO, and restores
/// desktop color at logon. Every step is idempotent; uninstall reverses all of them.
/// </summary>
public static class Installer
{
    public const string ContainerService = "NVDisplay.ContainerLocalSystem";
    private const string ContainerProcess = "NVDisplay.Container";
    private const string NvcpExe = "nvcplui.exe";
    private const string TaskFolder = @"\NvidiaControlPanelDotNET\";
    private const string SuppressTaskName = TaskFolder + "Suppress NVDisplay.Container";
    private const string ColorTaskName = TaskFolder + "Sign-in (desktop color, Store app redirect)";
    private const string IfeoKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\" + NvcpExe;
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\NvidiaControlPanelDotNET";
    private const string IcmKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ICM";
    private const string ExeName = "NvidiaControlPanelDotNET.exe";

    public static string InstallDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NvidiaControlPanelDotNET");

    public static string InstalledExe => Path.Combine(InstallDirectory, ExeName);

    private static string ShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "NVIDIA Control Panel .NET.lnk");

    public static InstallState Query()
    {
        using var ifeo = Registry.LocalMachine.OpenSubKey(IfeoKey);
        var debugger = ifeo?.GetValue("Debugger") as string;
        return new InstallState(
            File.Exists(InstalledExe),
            TaskExists(SuppressTaskName),
            TaskExists(ColorTaskName),
            debugger?.Contains(ExeName, StringComparison.OrdinalIgnoreCase) == true,
            ContainerStartMode(),
            Process.GetProcessesByName(ContainerProcess).Length);
    }

    public static void Install(Action<string> log)
    {
        RequireAdmin();

        log($"Copying files to {InstallDirectory}");
        CopySelf();

        log("Registering NVDisplay.Container suppression task (boot + service install/change events)");
        RegisterTask(SuppressTaskName, SuppressTaskXml());

        log("Registering desktop color restore task (logon)");
        RegisterTask(ColorTaskName, ColorTaskXml());

        log($"Redirecting {NvcpExe} launches to this app");
        using (var ifeo = Registry.LocalMachine.CreateSubKey(IfeoKey))
            ifeo.SetValue("Debugger", $"\"{InstalledExe}\" --redirected");
        foreach (var line in PackageRedirect.Enable(InstalledExe)) log("  " + line);

        log("Allowing full-range desktop gamma ramps (GdiIcmGammaRange)");
        using (var icm = Registry.LocalMachine.CreateSubKey(IcmKey))
            icm.SetValue("GdiIcmGammaRange", 256, RegistryValueKind.DWord);

        log("Creating Start menu shortcut and Apps & features entry");
        CreateShortcut();
        using (var u = Registry.LocalMachine.CreateSubKey(UninstallKey))
        {
            u.SetValue("DisplayName", "NVIDIA Control Panel .NET");
            u.SetValue("Publisher", "NvidiaControlPanelDotNET");
            u.SetValue("DisplayIcon", InstalledExe);
            u.SetValue("InstallLocation", InstallDirectory);
            u.SetValue("UninstallString", $"\"{InstalledExe}\" --uninstall");
            u.SetValue("NoModify", 1, RegistryValueKind.DWord);
            u.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }

        log("Suppressing NVDisplay.Container now");
        foreach (var line in SuppressContainer()) log("  " + line);
        log("Installed.");
    }

    public static void Uninstall(Action<string> log)
    {
        RequireAdmin();

        log("Removing scheduled tasks");
        DeleteTask(SuppressTaskName);
        DeleteTask(ColorTaskName);

        log($"Removing {NvcpExe} redirect");
        PackageRedirect.Disable();
        Registry.LocalMachine.DeleteSubKeyTree(IfeoKey, throwOnMissingSubKey: false);

        log("Removing shortcut and Apps & features entry");
        File.Delete(ShortcutPath);
        Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);

        log("Re-enabling NVDisplay.Container (automatic start)");
        foreach (var line in RestoreContainer()) log("  " + line);

        if (Directory.Exists(InstallDirectory))
        {
            log($"Removing {InstallDirectory}");
            if (IsRunningFromInstallDirectory())
            {
                // The running exe cannot delete itself; let cmd finish after this process exits.
                Process.Start(new ProcessStartInfo("cmd.exe",
                    $"/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"{InstallDirectory}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                });
            }
            else
            {
                Directory.Delete(InstallDirectory, recursive: true);
            }
        }

        log("Uninstalled. Desktop color settings in ProgramData were kept.");
    }

    /// <summary>
    /// The scheduled task entry point: disable and stop the display container service.
    /// The start type goes through SCM (sc config): SCM caches it, so a raw registry edit
    /// would not stop its failure-recovery from restarting a killed container.
    /// </summary>
    public static List<string> SuppressContainer()
    {
        var log = new List<string>();
        using var service = OpenContainerService();
        if (service is null)
        {
            log.Add($"{ContainerService} is not installed.");
            return log;
        }

        if (service.StartType != ServiceStartMode.Disabled)
        {
            var (code, output) = Run("sc.exe", $"config {ContainerService} start= disabled");
            log.Add(code == 0 ? "Service start type set to Disabled." : $"sc config failed: {output.Trim()}");
        }

        if (service.Status is not (ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending))
        {
            try
            {
                service.Stop(stopDependentServices: true);
            }
            catch (InvalidOperationException ex)
            {
                log.Add($"Stop request failed: {ex.InnerException?.Message ?? ex.Message}");
            }
        }

        try
        {
            service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
        }
        catch (System.ServiceProcess.TimeoutException)
        {
            log.Add("Service did not stop within 15 s; killing its processes.");
        }

        foreach (var p in Process.GetProcessesByName(ContainerProcess))
        {
            try
            {
                p.Kill();
                p.WaitForExit(5000);
                log.Add($"Killed {ContainerProcess} (PID {p.Id}).");
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                log.Add($"Could not kill PID {p.Id}: {ex.Message}");
            }
        }

        service.Refresh();
        log.Add($"Start mode: {service.StartType}, state: {service.Status}, processes: {Process.GetProcessesByName(ContainerProcess).Length}");
        return log;
    }

    private static List<string> RestoreContainer()
    {
        using var service = OpenContainerService();
        if (service is null) return [$"{ContainerService} is not installed."];

        var log = new List<string>();
        var (code, output) = Run("sc.exe", $"config {ContainerService} start= auto");
        if (code != 0) log.Add($"sc config failed: {output.Trim()}");
        try
        {
            if (service.Status == ServiceControllerStatus.Stopped) service.Start();
            service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ServiceProcess.TimeoutException)
        {
            log.Add($"Start failed: {ex.InnerException?.Message ?? ex.Message}");
        }

        service.Refresh();
        log.Add($"Start mode: {service.StartType}, state: {service.Status}");
        return log;
    }

    private static ServiceController? OpenContainerService()
    {
        var service = new ServiceController(ContainerService);
        try
        {
            _ = service.Status; // throws when the service does not exist
            return service;
        }
        catch (InvalidOperationException)
        {
            service.Dispose();
            return null;
        }
    }

    private static string ContainerStartMode()
    {
        using var service = OpenContainerService();
        return service is null ? "not installed" : $"{service.StartType} ({service.Status})";
    }

    private static void CopySelf()
    {
        var source = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        if (string.Equals(source, InstallDirectory, StringComparison.OrdinalIgnoreCase)) return;

        Directory.CreateDirectory(InstallDirectory);

        // Release builds are one self-contained exe, possibly renamed (Installer_*.exe) and sitting in Downloads:
        // copy only that file, under the canonical name.
        if (!File.Exists(Path.Combine(source, "NvidiaControlPanelDotNET.dll")))
        {
            File.Copy(Environment.ProcessPath!, InstalledExe, overwrite: true);
            return;
        }

        // Framework-dependent development build: copy the whole output folder.
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(InstallDirectory, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    private static bool IsRunningFromInstallDirectory() =>
        string.Equals(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar), InstallDirectory, StringComparison.OrdinalIgnoreCase);

    private static void CreateShortcut()
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell unavailable");
        dynamic shell = Activator.CreateInstance(shellType)!;
        var link = shell.CreateShortcut(ShortcutPath);
        link.TargetPath = InstalledExe;
        link.WorkingDirectory = InstallDirectory;
        link.Description = "NVIDIA Control Panel .NET";
        link.Save();
    }

    private static string SuppressTaskXml() => TaskXml(
        "Keep NVIDIA Display Container LS disabled across reboots and driver updates.",
        """
        <BootTrigger><Enabled>true</Enabled></BootTrigger>
        <EventTrigger><Enabled>true</Enabled><Delay>PT10S</Delay>
          <Subscription>&lt;QueryList&gt;&lt;Query Id="0" Path="System"&gt;&lt;Select Path="System"&gt;*[System[Provider[@Name='Service Control Manager'] and (EventID=7045 or EventID=7040)]]&lt;/Select&gt;&lt;/Query&gt;&lt;/QueryList&gt;</Subscription>
        </EventTrigger>
        """,
        "<UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel>",
        "--suppress-container");

    private static string ColorTaskXml() => TaskXml(
        "Reapply NVIDIA Control Panel .NET desktop color and refresh the Store-app redirect at sign-in.",
        "<LogonTrigger><Enabled>true</Enabled><Delay>PT5S</Delay></LogonTrigger>",
        "<GroupId>S-1-5-32-545</GroupId><RunLevel>LeastPrivilege</RunLevel>",
        "--logon");

    private static string TaskXml(string description, string triggers, string principal, string arguments) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Description>{SecurityElement.Escape(description)}</Description></RegistrationInfo>
          <Triggers>{triggers}</Triggers>
          <Principals><Principal id="Author">{principal}</Principal></Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <ExecutionTimeLimit>PT5M</ExecutionTimeLimit>
            <Enabled>true</Enabled>
          </Settings>
          <Actions Context="Author"><Exec>
            <Command>{SecurityElement.Escape(InstalledExe)}</Command>
            <Arguments>{arguments}</Arguments>
          </Exec></Actions>
        </Task>
        """;

    private static void RegisterTask(string name, string xml)
    {
        var file = Path.Combine(Path.GetTempPath(), $"ncpdotnet-{Guid.NewGuid():N}.xml");
        File.WriteAllText(file, xml, System.Text.Encoding.Unicode);
        try
        {
            var (code, output) = Run("schtasks.exe", $"/Create /TN \"{name}\" /XML \"{file}\" /F");
            if (code != 0) throw new InvalidOperationException($"schtasks /Create {name}: {output.Trim()}");
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static void DeleteTask(string name)
    {
        if (TaskExists(name)) Run("schtasks.exe", $"/Delete /TN \"{name}\" /F");
    }

    private static bool TaskExists(string name) => Run("schtasks.exe", $"/Query /TN \"{name}\"").Code == 0;

    private static (int Code, string Output) Run(string file, string args)
    {
        using var p = Process.Start(new ProcessStartInfo(file, args)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        var output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, output);
    }

    private static void RequireAdmin()
    {
        if (!Environment.IsPrivilegedProcess)
            throw new UnauthorizedAccessException("Installing or uninstalling requires administrator rights.");
    }
}
