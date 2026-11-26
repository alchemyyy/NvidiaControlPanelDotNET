using Microsoft.Win32;

namespace NvidiaControlPanelDotNET.Services;

/// <summary>
/// "Developer > Manage GPU Performance Counters". NVCP stores the choice as
/// RmProfilingAdminOnly (0 = all users, 1 = administrators only) in each NVIDIA
/// display adapter's class key; the driver reads it when it loads.
/// </summary>
public static class DeveloperSettings
{
    private const string DisplayClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
    private const string ValueName = "RmProfilingAdminOnly";

    private static IEnumerable<string> NvidiaAdapterKeys()
    {
        using var cls = Registry.LocalMachine.OpenSubKey(DisplayClass);
        if (cls is null) yield break;
        foreach (var name in cls.GetSubKeyNames())
        {
            if (!int.TryParse(name, out _)) continue; // skip "Properties" and friends
            using var adapter = cls.OpenSubKey(name);
            if (adapter?.GetValue("ProviderName") is string provider
                && provider.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
                yield return $@"{DisplayClass}\{name}";
        }
    }

    /// <summary>True when any user may read GPU performance counters. The driver default is administrators only.</summary>
    public static bool AllUsersCanProfile()
    {
        foreach (var path in NvidiaAdapterKeys())
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);
            if (key?.GetValue(ValueName) is int v) return v == 0;
        }

        return false;
    }

    /// <summary>Writes the choice to every NVIDIA adapter. Takes effect after the driver restarts or a reboot.</summary>
    public static int SetAllUsersCanProfile(bool allUsers)
    {
        var count = 0;
        foreach (var path in NvidiaAdapterKeys())
        {
            using var key = Registry.LocalMachine.OpenSubKey(path, writable: true)
                ?? throw new UnauthorizedAccessException("Administrator rights are required.");
            key.SetValue(ValueName, allUsers ? 0 : 1, RegistryValueKind.DWord);
            count++;
        }

        return count;
    }
}
