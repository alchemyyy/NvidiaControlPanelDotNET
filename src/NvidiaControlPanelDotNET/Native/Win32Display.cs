using System.Runtime.InteropServices;

namespace NvidiaControlPanelDotNET.Native;

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct DevMode
{
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
    public ushort SpecVersion;
    public ushort DriverVersion;
    public ushort Size;
    public ushort DriverExtra;
    public uint Fields;
    public int PositionX;
    public int PositionY;
    public uint DisplayOrientation;
    public uint DisplayFixedOutput;
    public short Color;
    public short Duplex;
    public short YResolution;
    public short TTOption;
    public short Collate;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
    public ushort LogPixels;
    public uint BitsPerPel;
    public uint PelsWidth;
    public uint PelsHeight;
    public uint DisplayFlags;
    public uint DisplayFrequency;
    public uint IcmMethod;
    public uint IcmIntent;
    public uint MediaType;
    public uint DitherType;
    public uint Reserved1;
    public uint Reserved2;
    public uint PanningWidth;
    public uint PanningHeight;

    public static DevMode Create() => new() { DeviceName = string.Empty, FormName = string.Empty, Size = (ushort)Marshal.SizeOf<DevMode>() };
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct DisplayDevice
{
    public int Cb;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
    public uint StateFlags;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceId;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;

    public static DisplayDevice Create() => new() { Cb = Marshal.SizeOf<DisplayDevice>() };
}

public sealed record DisplayMode(uint Width, uint Height, uint Frequency, uint BitsPerPel);

public sealed record GdiDisplay(string DeviceName, string AdapterName, string MonitorName, bool IsPrimary)
{
    public string Label => $"{MonitorName} ({DeviceName.Replace(@"\\.\", string.Empty)}){(IsPrimary ? " — primary" : string.Empty)}";
}

/// <summary>GDI display enumeration, mode switching and gamma ramps (the parts of NVCP Windows owns).</summary>
public static class Win32Display
{
    private const uint AttachedToDesktop = 0x1;
    private const uint PrimaryDevice = 0x4;
    private const int EnumCurrentSettings = -1;
    private const uint DmPelsWidth = 0x80000, DmPelsHeight = 0x100000, DmDisplayFrequency = 0x400000, DmDisplayOrientation = 0x80;
    private const uint CdsUpdateRegistry = 0x1, CdsTest = 0x2;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string? device, uint index, ref DisplayDevice dd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettingsEx(string device, int modeNum, ref DevMode mode, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsEx(string device, ref DevMode mode, nint hwnd, uint flags, nint param);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateDC(string driver, string device, string? output, nint initData);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern bool SetDeviceGammaRamp(nint hdc, ushort[] ramp);

    public static List<GdiDisplay> EnumDisplays()
    {
        var result = new List<GdiDisplay>();
        var adapter = DisplayDevice.Create();
        for (uint i = 0; EnumDisplayDevices(null, i, ref adapter, 0); i++, adapter = DisplayDevice.Create())
        {
            if ((adapter.StateFlags & AttachedToDesktop) == 0) continue;
            var monitor = DisplayDevice.Create();
            var monitorName = EnumDisplayDevices(adapter.DeviceName, 0, ref monitor, 0) ? monitor.DeviceString : "Display";
            result.Add(new GdiDisplay(adapter.DeviceName, adapter.DeviceString, monitorName, (adapter.StateFlags & PrimaryDevice) != 0));
        }

        return result;
    }

    private static DevMode GetCurrentMode(string device)
    {
        var mode = DevMode.Create();
        if (!EnumDisplaySettingsEx(device, EnumCurrentSettings, ref mode, 0))
            throw new InvalidOperationException($"EnumDisplaySettingsEx failed for {device}");
        return mode;
    }

    /// <summary>Current mode with width/height in the panel's native (landscape-orientation) terms.</summary>
    public static (DisplayMode Mode, uint Orientation) GetCurrent(string device)
    {
        var m = GetCurrentMode(device);
        var (w, h) = m.DisplayOrientation % 2 == 1 ? (m.PelsHeight, m.PelsWidth) : (m.PelsWidth, m.PelsHeight);
        return (new DisplayMode(w, h, m.DisplayFrequency, m.BitsPerPel), m.DisplayOrientation);
    }

    /// <summary>Modes the driver exposes, in native orientation, deduplicated, best first.</summary>
    public static List<DisplayMode> EnumModes(string device)
    {
        var set = new HashSet<DisplayMode>();
        var mode = DevMode.Create();
        for (var i = 0; EnumDisplaySettingsEx(device, i, ref mode, 0); i++, mode = DevMode.Create())
        {
            if (mode.BitsPerPel != 32) continue;
            var (w, h) = mode.DisplayOrientation % 2 == 1 ? (mode.PelsHeight, mode.PelsWidth) : (mode.PelsWidth, mode.PelsHeight);
            set.Add(new DisplayMode(w, h, mode.DisplayFrequency, mode.BitsPerPel));
        }

        return set.OrderByDescending(m => m.Width * m.Height).ThenByDescending(m => m.Frequency).ToList();
    }

    /// <summary>Applies resolution, refresh rate and orientation (0..3 = 0°, 90°, 180°, 270°) persistently.</summary>
    public static void SetMode(string device, uint width, uint height, uint frequency, uint orientation)
    {
        var mode = GetCurrentMode(device);
        var rotated = orientation % 2 == 1;
        mode.PelsWidth = rotated ? height : width;
        mode.PelsHeight = rotated ? width : height;
        mode.DisplayFrequency = frequency;
        mode.DisplayOrientation = orientation;
        mode.Fields = DmPelsWidth | DmPelsHeight | DmDisplayFrequency | DmDisplayOrientation;

        var test = ChangeDisplaySettingsEx(device, ref mode, 0, CdsTest, 0);
        if (test != 0) throw new InvalidOperationException($"The display rejected this mode (DISP_CHANGE {test}).");
        var result = ChangeDisplaySettingsEx(device, ref mode, 0, CdsUpdateRegistry, 0);
        if (result is not (0 or 1)) throw new InvalidOperationException($"ChangeDisplaySettingsEx failed (DISP_CHANGE {result}).");
    }

    /// <summary>Loads a 3×256 gamma ramp (R, G, B) into the display's hardware LUT.</summary>
    public static void SetGammaRamp(string device, ushort[] ramp)
    {
        var dc = CreateDC(device, device, null, 0);
        if (dc == 0) throw new InvalidOperationException($"CreateDC failed for {device}");
        try
        {
            if (!SetDeviceGammaRamp(dc, ramp))
                throw new InvalidOperationException(
                    "Windows rejected the gamma ramp. Extreme values need the installer (it enables the full GDI gamma range).");
        }
        finally
        {
            DeleteDC(dc);
        }
    }
}
