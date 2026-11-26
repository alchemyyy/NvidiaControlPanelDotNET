using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NvidiaControlPanelDotNET.Services;

/// <summary>
/// The current NVIDIA Control Panel is a Store package, and package activation ignores
/// Image File Execution Options. The supported hook is IPackageDebugSettings: Windows starts
/// the registered "debugger" with <c>-p &lt;pid&gt; -tid &lt;tid&gt;</c> while the app is still
/// suspended, so the handler can terminate it and open this app instead. The registration is
/// per user and per package version, hence it is refreshed at every sign-in.
/// </summary>
public static class PackageRedirect
{
    public const string Argument = "--redirected-package";
    private const string PackagePrefix = "NVIDIACorp.NVIDIAControlPanel_";
    private const string RepositoryKey = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    [ComImport, Guid("F27C3930-8029-4AD1-94E3-3DBA417810C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPackageDebugSettings
    {
        void EnableDebugging([MarshalAs(UnmanagedType.LPWStr)] string packageFullName,
            [MarshalAs(UnmanagedType.LPWStr)] string? debuggerCommandLine, nint environment);

        void DisableDebugging([MarshalAs(UnmanagedType.LPWStr)] string packageFullName);
    }

    [ComImport, Guid("B1AEC16F-2383-4852-B0E9-8F0B1DC66B4D")]
    private class PackageDebugSettings;

    /// <summary>Installed NVIDIA Control Panel package full names for the current user.</summary>
    public static List<string> FindPackages()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RepositoryKey);
        return key?.GetSubKeyNames().Where(n => n.StartsWith(PackagePrefix, StringComparison.OrdinalIgnoreCase)).ToList() ?? [];
    }

    public static List<string> Enable(string exePath)
    {
        var settings = (IPackageDebugSettings)new PackageDebugSettings();
        var log = new List<string>();
        foreach (var package in FindPackages())
        {
            settings.EnableDebugging(package, $"\"{exePath}\" {Argument}", 0);
            log.Add($"Redirecting package {package}");
        }

        if (log.Count == 0) log.Add("NVIDIA Control Panel Store package not installed for this user.");
        return log;
    }

    public static void Disable()
    {
        var settings = (IPackageDebugSettings)new PackageDebugSettings();
        foreach (var package in FindPackages())
            settings.DisableDebugging(package);
    }

    /// <summary>Handles "<c>--redirected-package -p PID -tid TID</c>": kill the suspended NVIDIA app.</summary>
    public static void TerminateSuspendedApp(string[] args)
    {
        var i = Array.IndexOf(args, "-p");
        if (i < 0 || i + 1 >= args.Length || !int.TryParse(args[i + 1], out var pid)) return;
        try
        {
            using var p = Process.GetProcessById(pid);
            p.Kill();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Already gone.
        }
    }
}
