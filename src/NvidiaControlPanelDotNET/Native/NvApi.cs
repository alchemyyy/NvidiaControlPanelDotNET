using System.Runtime.InteropServices;

namespace NvidiaControlPanelDotNET.Native;

public enum NvStatus
{
    Ok = 0,
    Error = -1,
    LibraryNotFound = -2,
    NoImplementation = -3,
    ApiNotInitialized = -4,
    InvalidArgument = -5,
    NvidiaDeviceNotFound = -6,
    EndEnumeration = -7,
    InvalidHandle = -8,
    IncompatibleStructVersion = -9,
    NotSupported = -104,
    InvalidUserPrivilege = -137,
    SettingNotFound = -160,
    ProfileNotFound = -163,
    ProfileNameInUse = -164,
    ExecutableNotFound = -166,
    ExecutableAlreadyInUse = -167,
    DatatypeMismatch = -168,
    AccessDenied = -175,
}

public enum NvdrsSettingType : uint
{
    Dword = 0,
    Binary = 1,
    String = 2,
    WString = 3,
}

public enum NvdrsSettingLocation : uint
{
    Current = 0,
    Global = 1,
    Base = 2,
    Default = 3,
}

public sealed class NvApiException(string function, NvStatus status)
    : Exception($"{function} failed: {NvApi.Describe(status)}")
{
    public NvStatus Status { get; } = status;
}

// Layouts follow nvapi.h (NVAPI_UNICODE_STRING_MAX = 2048 wide chars, binary data 4096 bytes).
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 4100)]
public unsafe struct NvdrsSettingUnion
{
    public fixed byte Raw[4100];

    public uint Dword
    {
        readonly get { fixed (byte* p = Raw) return *(uint*)p; }
        set { fixed (byte* p = Raw) { new Span<byte>(p, 4100).Clear(); *(uint*)p = value; } }
    }

    public string WString
    {
        readonly get { fixed (byte* p = Raw) return new string((char*)p, 0, NvApi.StringLength((char*)p, 2050)); }
        set
        {
            fixed (byte* p = Raw)
            {
                var span = new Span<char>(p, 2050);
                span.Clear();
                value.AsSpan(0, Math.Min(value.Length, 2047)).CopyTo(span);
            }
        }
    }

    public readonly byte[] Binary
    {
        get
        {
            fixed (byte* p = Raw)
            {
                var len = (int)Math.Min(*(uint*)p, 4096u);
                return new ReadOnlySpan<byte>(p + 4, len).ToArray();
            }
        }
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct NvdrsSetting
{
    public uint Version;
    public fixed char SettingName[2048];
    public uint SettingId;
    public NvdrsSettingType SettingType;
    public NvdrsSettingLocation SettingLocation;
    public uint IsCurrentPredefined;
    public uint IsPredefinedValid;
    public NvdrsSettingUnion PredefinedValue;
    public NvdrsSettingUnion CurrentValue;

    public static readonly uint Ver = NvApi.MakeVersion<NvdrsSetting>(1);
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct NvdrsSettingValues
{
    public uint Version;
    public uint NumSettingValues;
    public NvdrsSettingType SettingType;
    public NvdrsSettingUnion DefaultValue;
    public fixed byte SettingValues[100 * 4100];

    public static readonly uint Ver = NvApi.MakeVersion<NvdrsSettingValues>(1);
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct NvdrsProfile
{
    public uint Version;
    public fixed char ProfileName[2048];
    public uint GpuSupport;
    public uint IsPredefined;
    public uint NumOfApps;
    public uint NumOfSettings;

    public static readonly uint Ver = NvApi.MakeVersion<NvdrsProfile>(1);
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct NvdrsApplicationV4
{
    public uint Version;
    public uint IsPredefined;
    public fixed char AppName[2048];
    public fixed char UserFriendlyName[2048];
    public fixed char Launcher[2048];
    public fixed char FileInFolder[2048];
    public uint Flags; // bit0 isMetro, bit1 isCommandLine
    public fixed char CommandLine[2048];

    public static readonly uint Ver = NvApi.MakeVersion<NvdrsApplicationV4>(4);
}

[StructLayout(LayoutKind.Sequential)]
public struct NvGpuThermalSensor
{
    public int Controller;
    public int DefaultMinTemp;
    public int DefaultMaxTemp;
    public int CurrentTemp;
    public int Target;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct NvGpuThermalSettings
{
    public uint Version;
    public uint Count;
    public NvGpuThermalSensor Sensor0;
    public NvGpuThermalSensor Sensor1;
    public NvGpuThermalSensor Sensor2;

    public static readonly uint Ver = NvApi.MakeVersion<NvGpuThermalSettings>(2);
}

[StructLayout(LayoutKind.Sequential)]
public struct NvDisplayDriverMemoryInfo
{
    public uint Version;
    public uint DedicatedVideoMemory;
    public uint AvailableDedicatedVideoMemory;
    public uint SystemVideoMemory;
    public uint SharedSystemMemory;
    public uint CurAvailableDedicatedVideoMemory;

    public static readonly uint Ver = NvApi.MakeVersion<NvDisplayDriverMemoryInfo>(2);
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct NvGpuDynamicPstatesInfoEx
{
    public uint Version;
    public uint Flags;
    public fixed uint Utilization[16]; // 8 x { bIsPresent, percentage }

    public static readonly uint Ver = NvApi.MakeVersion<NvGpuDynamicPstatesInfoEx>(1);
}

[StructLayout(LayoutKind.Sequential)]
public struct NvDvcInfoEx
{
    public uint Version;
    public int CurrentLevel;
    public int MinLevel;
    public int MaxLevel;
    public int DefaultLevel;

    public static readonly uint Ver = NvApi.MakeVersion<NvDvcInfoEx>(1);
}

[StructLayout(LayoutKind.Sequential)]
public struct NvHueInfo
{
    public uint Version;
    public int CurrentAngle;
    public int DefaultAngle;

    public static readonly uint Ver = NvApi.MakeVersion<NvHueInfo>(1);
}

public enum NvColorFormat : byte { Rgb = 0, Ycbcr422 = 1, Ycbcr444 = 2, Ycbcr420 = 3, Default = 0xFE, Auto = 0xFF }
public enum NvDynamicRange : byte { Full = 0, Limited = 1, Auto = 2 }
public enum NvBpc : uint { Default = 0, Bpc6 = 1, Bpc8 = 2, Bpc10 = 3, Bpc12 = 4, Bpc16 = 5 }
public enum NvColorSelectionPolicy : uint { User = 0, BestQuality = 1 }

/// <summary>NV_COLOR_DATA_V5 (24 bytes): drives "Output color depth / format / dynamic range".</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NvColorData
{
    public uint Version;
    public ushort Size;
    public byte Command;       // 1 get, 2 set, 3 is-supported, 4 get-default
    private byte _pad0;        // the data block is 4-byte aligned at offset 8
    public NvColorFormat ColorFormat;
    public byte Colorimetry;
    public NvDynamicRange DynamicRange;
    private byte _pad1;
    public NvBpc Bpc;
    public NvColorSelectionPolicy SelectionPolicy;
    public uint DesktopDepth;
}

/// <summary>
/// Thin, allocation-free binding to nvapi64.dll resolved through nvapi_QueryInterface,
/// the only export of the driver library. IDs match the public NVAPI SDK / Profile Inspector.
/// A null entry means the installed driver does not expose that function.
/// </summary>
public static unsafe class NvApi
{
    public static bool IsAvailable { get; }
    public static string? LoadError { get; }

    static NvApi()
    {
        if (!NativeLibrary.TryLoad("nvapi64.dll", out var lib))
        {
            LoadError = "nvapi64.dll not found. Is an NVIDIA driver installed?";
            return;
        }

        if (!NativeLibrary.TryGetExport(lib, "nvapi_QueryInterface", out var qi))
        {
            LoadError = "nvapi64.dll does not export nvapi_QueryInterface.";
            return;
        }

        var query = (delegate* unmanaged[Cdecl]<uint, nint>)qi;
        nint Q(uint id, uint fallback = 0)
        {
            var p = query(id);
            return p == 0 && fallback != 0 ? query(fallback) : p;
        }

        _initialize = (delegate* unmanaged[Cdecl]<NvStatus>)Q(0x0150E828);
        if (_initialize == null)
        {
            LoadError = "NvAPI_Initialize is unavailable.";
            return;
        }

        var status = _initialize();
        if (status != NvStatus.Ok)
        {
            LoadError = $"NvAPI_Initialize failed: {status}";
            return;
        }

        _getErrorMessage = (delegate* unmanaged[Cdecl]<NvStatus, byte*, NvStatus>)Q(0x6C2D048C);
        _getDriverAndBranchVersion = (delegate* unmanaged[Cdecl]<uint*, byte*, NvStatus>)Q(0x2926AAAD);
        _enumPhysicalGpus = (delegate* unmanaged[Cdecl]<nint*, uint*, NvStatus>)Q(0xE5AC921F);
        _gpuGetFullName = (delegate* unmanaged[Cdecl]<nint, byte*, NvStatus>)Q(0xCEEE8E9F);
        _gpuGetThermalSettings = (delegate* unmanaged[Cdecl]<nint, uint, NvGpuThermalSettings*, NvStatus>)Q(0xE3640A56);
        _gpuGetMemoryInfo = (delegate* unmanaged[Cdecl]<nint, NvDisplayDriverMemoryInfo*, NvStatus>)Q(0x07F9B368);
        _gpuGetDynamicPstatesInfoEx = (delegate* unmanaged[Cdecl]<nint, NvGpuDynamicPstatesInfoEx*, NvStatus>)Q(0x60DED2ED);
        _enumNvidiaDisplayHandle = (delegate* unmanaged[Cdecl]<uint, nint*, NvStatus>)Q(0x9ABDD40D);
        _getAssociatedNvidiaDisplayName = (delegate* unmanaged[Cdecl]<nint, byte*, NvStatus>)Q(0x22A78B05);
        _getDvcInfoEx = (delegate* unmanaged[Cdecl]<nint, uint, NvDvcInfoEx*, NvStatus>)Q(0x0E45002D);
        _setDvcLevelEx = (delegate* unmanaged[Cdecl]<nint, uint, NvDvcInfoEx*, NvStatus>)Q(0x4A82C2B1);
        _getHueInfo = (delegate* unmanaged[Cdecl]<nint, uint, NvHueInfo*, NvStatus>)Q(0x95B64341);
        _setHueAngle = (delegate* unmanaged[Cdecl]<nint, uint, int, NvStatus>)Q(0xF5A0F22C);
        _getDisplayIdByDisplayName = (delegate* unmanaged[Cdecl]<byte*, uint*, NvStatus>)Q(0xAE457190);
        _colorControl = (delegate* unmanaged[Cdecl]<uint, NvColorData*, NvStatus>)Q(0x92F9D80D);

        DrsCreateSession = (delegate* unmanaged[Cdecl]<nint*, NvStatus>)Q(0x0694D52E);
        DrsDestroySession = (delegate* unmanaged[Cdecl]<nint, NvStatus>)Q(0xDAD9CFF8);
        DrsLoadSettings = (delegate* unmanaged[Cdecl]<nint, NvStatus>)Q(0x375DBD6B);
        DrsSaveSettings = (delegate* unmanaged[Cdecl]<nint, NvStatus>)Q(0xFCBC7E14);
        DrsCreateProfile = (delegate* unmanaged[Cdecl]<nint, NvdrsProfile*, nint*, NvStatus>)Q(0xCC176068);
        DrsDeleteProfile = (delegate* unmanaged[Cdecl]<nint, nint, NvStatus>)Q(0x17093206);
        DrsGetProfileInfo = (delegate* unmanaged[Cdecl]<nint, nint, NvdrsProfile*, NvStatus>)Q(0x61CD6FD6);
        DrsFindProfileByName = (delegate* unmanaged[Cdecl]<nint, char*, nint*, NvStatus>)Q(0x7E4A9A0B);
        DrsEnumProfiles = (delegate* unmanaged[Cdecl]<nint, uint, nint*, NvStatus>)Q(0xBC371EE0);
        DrsGetNumProfiles = (delegate* unmanaged[Cdecl]<nint, uint*, NvStatus>)Q(0x1DAE4FBC);
        DrsGetBaseProfile = (delegate* unmanaged[Cdecl]<nint, nint*, NvStatus>)Q(0xDA8466A0);
        DrsCreateApplication = (delegate* unmanaged[Cdecl]<nint, nint, NvdrsApplicationV4*, NvStatus>)Q(0x4347A9DE);
        DrsDeleteApplicationEx = (delegate* unmanaged[Cdecl]<nint, nint, NvdrsApplicationV4*, NvStatus>)Q(0xC5EA85A1);
        DrsEnumApplications = (delegate* unmanaged[Cdecl]<nint, nint, uint, uint*, NvdrsApplicationV4*, NvStatus>)Q(0x7FA2173A);
        DrsFindApplicationByName = (delegate* unmanaged[Cdecl]<nint, char*, nint*, NvdrsApplicationV4*, NvStatus>)Q(0xEEE566B2);
        // Driver-internal variants first (as used by Profile Inspector), public SDK IDs as fallback.
        DrsSetSettingInternal = (delegate* unmanaged[Cdecl]<nint, nint, NvdrsSetting*, uint, uint, NvStatus>)query(0x8A2CF5F5);
        DrsSetSetting = (delegate* unmanaged[Cdecl]<nint, nint, NvdrsSetting*, NvStatus>)query(0x577DD202);
        DrsGetSettingInternal = (delegate* unmanaged[Cdecl]<nint, nint, uint, NvdrsSetting*, uint*, NvStatus>)query(0xEA99498D);
        DrsGetSetting = (delegate* unmanaged[Cdecl]<nint, nint, uint, NvdrsSetting*, NvStatus>)query(0x73BF8338);
        DrsEnumAvailableSettingIds = (delegate* unmanaged[Cdecl]<uint*, uint*, NvStatus>)Q(0xE5DE48E5, 0xF020614A);
        DrsEnumAvailableSettingValues = (delegate* unmanaged[Cdecl]<uint, uint*, NvdrsSettingValues*, NvStatus>)Q(0x2EC39F90);
        DrsGetSettingNameFromId = (delegate* unmanaged[Cdecl]<uint, char*, NvStatus>)Q(0x1EB13791, 0xD61CBE6E);
        DrsDeleteProfileSetting = (delegate* unmanaged[Cdecl]<nint, nint, uint, NvStatus>)Q(0xD20D29DF, 0xE4A26362);
        DrsRestoreProfileDefault = (delegate* unmanaged[Cdecl]<nint, nint, NvStatus>)Q(0xFA5F6134);
        DrsRestoreProfileDefaultSetting = (delegate* unmanaged[Cdecl]<nint, nint, uint, NvStatus>)Q(0x7DD5B261, 0x53F0381E);

        IsAvailable = true;
    }

    private static readonly delegate* unmanaged[Cdecl]<NvStatus> _initialize;
    private static readonly delegate* unmanaged[Cdecl]<NvStatus, byte*, NvStatus> _getErrorMessage;
    private static readonly delegate* unmanaged[Cdecl]<uint*, byte*, NvStatus> _getDriverAndBranchVersion;
    private static readonly delegate* unmanaged[Cdecl]<nint*, uint*, NvStatus> _enumPhysicalGpus;
    private static readonly delegate* unmanaged[Cdecl]<nint, byte*, NvStatus> _gpuGetFullName;
    private static readonly delegate* unmanaged[Cdecl]<nint, uint, NvGpuThermalSettings*, NvStatus> _gpuGetThermalSettings;
    private static readonly delegate* unmanaged[Cdecl]<nint, NvDisplayDriverMemoryInfo*, NvStatus> _gpuGetMemoryInfo;
    private static readonly delegate* unmanaged[Cdecl]<nint, NvGpuDynamicPstatesInfoEx*, NvStatus> _gpuGetDynamicPstatesInfoEx;
    private static readonly delegate* unmanaged[Cdecl]<uint, nint*, NvStatus> _enumNvidiaDisplayHandle;
    private static readonly delegate* unmanaged[Cdecl]<nint, byte*, NvStatus> _getAssociatedNvidiaDisplayName;
    private static readonly delegate* unmanaged[Cdecl]<nint, uint, NvDvcInfoEx*, NvStatus> _getDvcInfoEx;
    private static readonly delegate* unmanaged[Cdecl]<nint, uint, NvDvcInfoEx*, NvStatus> _setDvcLevelEx;
    private static readonly delegate* unmanaged[Cdecl]<nint, uint, NvHueInfo*, NvStatus> _getHueInfo;
    private static readonly delegate* unmanaged[Cdecl]<nint, uint, int, NvStatus> _setHueAngle;
    private static readonly delegate* unmanaged[Cdecl]<byte*, uint*, NvStatus> _getDisplayIdByDisplayName;
    private static readonly delegate* unmanaged[Cdecl]<uint, NvColorData*, NvStatus> _colorControl;

    internal static readonly delegate* unmanaged[Cdecl]<nint*, NvStatus> DrsCreateSession;
    internal static readonly delegate* unmanaged[Cdecl]<nint, NvStatus> DrsDestroySession;
    internal static readonly delegate* unmanaged[Cdecl]<nint, NvStatus> DrsLoadSettings;
    internal static readonly delegate* unmanaged[Cdecl]<nint, NvStatus> DrsSaveSettings;
    internal static readonly delegate* unmanaged[Cdecl]<nint, NvdrsProfile*, nint*, NvStatus> DrsCreateProfile;
    internal static readonly delegate* unmanaged[Cdecl]<nint, nint, NvStatus> DrsDeleteProfile;
    internal static readonly delegate* unmanaged[Cdecl]<nint, nint, NvdrsProfile*, NvStatus> DrsGetProfileInfo;
    internal static readonly delegate* unmanaged[Cdecl]<nint, char*, nint*, NvStatus> DrsFindProfileByName;
    internal static readonly delegate* unmanaged[Cdecl]<nint, uint, nint*, NvStatus> DrsEnumProfiles;
    internal static readonly delegate* unmanaged[Cdecl]<nint, uint*, NvStatus> DrsGetNumProfiles;
    internal static readonly delegate* unmanaged[Cdecl]<nint, nint*, NvStatus> DrsGetBaseProfile;
    internal static readonly delegate* unmanaged[Cdecl]<nint, nint, NvdrsApplicationV4*, NvStatus> DrsCreateApplication;
    internal static readonly delegate* unmanaged[Cdecl]<nint, nint, NvdrsApplicationV4*, NvStatus> DrsDeleteApplicationEx;
    internal static readonly delegate* unmanaged[Cdecl]<nint, nint, uint, uint*, NvdrsApplicationV4*, NvStatus> DrsEnumApplications;
    internal static readonly delegate* unmanaged[Cdecl]<nint, char*, nint*, NvdrsApplicationV4*, NvStatus> DrsFindApplicationByName;
    internal static readonly delegate* unmanaged[Cdecl]<nint, nint, NvdrsSetting*, uint, uint, NvStatus> DrsSetSettingInternal;
    internal static readonly delegate* unmanaged[Cdecl]<nint, nint, NvdrsSetting*, NvStatus> DrsSetSetting;
    internal static readonly delegate* unmanaged[Cdecl]<nint, nint, uint, NvdrsSetting*, uint*, NvStatus> DrsGetSettingInternal;
    internal static readonly delegate* unmanaged[Cdecl]<nint, nint, uint, NvdrsSetting*, NvStatus> DrsGetSetting;
    internal static readonly delegate* unmanaged[Cdecl]<uint*, uint*, NvStatus> DrsEnumAvailableSettingIds;
    internal static readonly delegate* unmanaged[Cdecl]<uint, uint*, NvdrsSettingValues*, NvStatus> DrsEnumAvailableSettingValues;
    internal static readonly delegate* unmanaged[Cdecl]<uint, char*, NvStatus> DrsGetSettingNameFromId;
    internal static readonly delegate* unmanaged[Cdecl]<nint, nint, uint, NvStatus> DrsDeleteProfileSetting;
    internal static readonly delegate* unmanaged[Cdecl]<nint, nint, NvStatus> DrsRestoreProfileDefault;
    internal static readonly delegate* unmanaged[Cdecl]<nint, nint, uint, NvStatus> DrsRestoreProfileDefaultSetting;

    public static uint MakeVersion<T>(int version) where T : unmanaged => (uint)(sizeof(T) | (version << 16));

    internal static int StringLength(char* p, int max)
    {
        var i = 0;
        while (i < max && p[i] != '\0') i++;
        return i;
    }

    internal static string FromAnsi(byte* p, int max)
    {
        var len = 0;
        while (len < max && p[len] != 0) len++;
        return System.Text.Encoding.ASCII.GetString(p, len);
    }

    internal static void Check(NvStatus status, string function)
    {
        if (status != NvStatus.Ok) throw new NvApiException(function, status);
    }

    internal static void Require(void* fn, string function)
    {
        if (fn == null) throw new NvApiException(function, NvStatus.NoImplementation);
    }

    public static string Describe(NvStatus status)
    {
        if (IsAvailable && _getErrorMessage != null)
        {
            var buf = stackalloc byte[64];
            if (_getErrorMessage(status, buf) == NvStatus.Ok)
            {
                var text = FromAnsi(buf, 64);
                if (text.Length > 0) return $"{text} ({(int)status})";
            }
        }

        return $"{status} ({(int)status})";
    }

    public static (uint Version, string Branch) GetDriverVersion()
    {
        Require(_getDriverAndBranchVersion, "NvAPI_SYS_GetDriverAndBranchVersion");
        uint version;
        var branch = stackalloc byte[64];
        Check(_getDriverAndBranchVersion(&version, branch), "NvAPI_SYS_GetDriverAndBranchVersion");
        return (version, FromAnsi(branch, 64));
    }

    public static nint[] EnumPhysicalGpus()
    {
        Require(_enumPhysicalGpus, "NvAPI_EnumPhysicalGPUs");
        var handles = stackalloc nint[64];
        uint count;
        Check(_enumPhysicalGpus(handles, &count), "NvAPI_EnumPhysicalGPUs");
        return new ReadOnlySpan<nint>(handles, (int)count).ToArray();
    }

    public static string GetGpuName(nint gpu)
    {
        Require(_gpuGetFullName, "NvAPI_GPU_GetFullName");
        var buf = stackalloc byte[64];
        Check(_gpuGetFullName(gpu, buf), "NvAPI_GPU_GetFullName");
        return FromAnsi(buf, 64);
    }

    /// <summary>Returns the GPU core temperature in °C or null when unsupported.</summary>
    public static int? GetGpuTemperature(nint gpu)
    {
        if (_gpuGetThermalSettings == null) return null;
        var t = new NvGpuThermalSettings { Version = NvGpuThermalSettings.Ver };
        // sensorIndex 15 = NVAPI_THERMAL_TARGET_ALL
        return _gpuGetThermalSettings(gpu, 15, &t) == NvStatus.Ok && t.Count > 0 ? t.Sensor0.CurrentTemp : null;
    }

    public static NvDisplayDriverMemoryInfo? GetMemoryInfo(nint gpu)
    {
        if (_gpuGetMemoryInfo == null) return null;
        var m = new NvDisplayDriverMemoryInfo { Version = NvDisplayDriverMemoryInfo.Ver };
        return _gpuGetMemoryInfo(gpu, &m) == NvStatus.Ok ? m : null;
    }

    /// <summary>GPU (graphics engine) utilization in percent, or null.</summary>
    public static (uint Gpu, uint FrameBuffer, uint Video)? GetUtilization(nint gpu)
    {
        if (_gpuGetDynamicPstatesInfoEx == null) return null;
        var p = new NvGpuDynamicPstatesInfoEx { Version = NvGpuDynamicPstatesInfoEx.Ver };
        if (_gpuGetDynamicPstatesInfoEx(gpu, &p) != NvStatus.Ok) return null;
        return (p.Utilization[1], p.Utilization[3], p.Utilization[5]);
    }

    public static List<(nint Handle, string Name)> EnumDisplays()
    {
        var result = new List<(nint, string)>();
        if (_enumNvidiaDisplayHandle == null) return result;
        var name = stackalloc byte[64];
        for (uint i = 0; ; i++)
        {
            nint h;
            if (_enumNvidiaDisplayHandle(i, &h) != NvStatus.Ok) break;
            var label = _getAssociatedNvidiaDisplayName != null && _getAssociatedNvidiaDisplayName(h, name) == NvStatus.Ok
                ? FromAnsi(name, 64)
                : $"Display {i + 1}";
            result.Add((h, label));
        }

        return result;
    }

    public static NvDvcInfoEx? GetDigitalVibrance(nint display)
    {
        if (_getDvcInfoEx == null) return null;
        var info = new NvDvcInfoEx { Version = NvDvcInfoEx.Ver };
        return _getDvcInfoEx(display, 0, &info) == NvStatus.Ok ? info : null;
    }

    public static void SetDigitalVibrance(nint display, int level)
    {
        Require(_setDvcLevelEx, "NvAPI_SetDVCLevelEx");
        var info = new NvDvcInfoEx { Version = NvDvcInfoEx.Ver, CurrentLevel = level };
        Check(_setDvcLevelEx(display, 0, &info), "NvAPI_SetDVCLevelEx");
    }

    public static NvHueInfo? GetHue(nint display)
    {
        if (_getHueInfo == null) return null;
        var info = new NvHueInfo { Version = NvHueInfo.Ver };
        return _getHueInfo(display, 0, &info) == NvStatus.Ok ? info : null;
    }

    public static void SetHue(nint display, int angle)
    {
        Require(_setHueAngle, "NvAPI_SetHUEAngle");
        Check(_setHueAngle(display, 0, angle), "NvAPI_SetHUEAngle");
    }

    /// <summary>NVIDIA display ID for a GDI name such as <c>\\.\DISPLAY1</c>, or null.</summary>
    public static uint? GetDisplayId(string gdiName)
    {
        if (_getDisplayIdByDisplayName == null) return null;
        var ansi = System.Text.Encoding.ASCII.GetBytes(gdiName + "\0");
        uint id;
        fixed (byte* p = ansi)
            return _getDisplayIdByDisplayName(p, &id) == NvStatus.Ok ? id : null;
    }

    public static NvColorData? GetColorData(uint displayId)
    {
        if (_colorControl == null) return null;
        var d = NewColorData(1);
        return _colorControl(displayId, &d) == NvStatus.Ok ? d : null;
    }

    public static void SetColorData(uint displayId, NvColorFormat format, NvDynamicRange range, NvBpc bpc, NvColorSelectionPolicy policy)
    {
        Require(_colorControl, "NvAPI_Disp_ColorControl");
        var d = NewColorData(2);
        d.ColorFormat = format;
        d.Colorimetry = 0xFF; // auto
        d.DynamicRange = range;
        d.Bpc = bpc;
        d.SelectionPolicy = policy;
        Check(_colorControl(displayId, &d), "NvAPI_Disp_ColorControl");
    }

    private static NvColorData NewColorData(byte command) => new()
    {
        Version = MakeVersion<NvColorData>(5),
        Size = (ushort)sizeof(NvColorData),
        Command = command,
    };
}
