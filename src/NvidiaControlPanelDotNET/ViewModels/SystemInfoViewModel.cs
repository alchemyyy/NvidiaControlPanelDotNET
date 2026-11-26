using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using NvidiaControlPanelDotNET.Native;

namespace NvidiaControlPanelDotNET.ViewModels;

public sealed partial class GpuViewModel(nint handle, string name) : ObservableObject
{
    public nint Handle { get; } = handle;
    public string Name { get; } = name;

    [ObservableProperty]
    public partial string Temperature { get; set; } = "n/a";

    [ObservableProperty]
    public partial string Utilization { get; set; } = "n/a";

    [ObservableProperty]
    public partial string Memory { get; set; } = "n/a";

    [ObservableProperty]
    public partial double MemoryPercent { get; set; }

    public void Refresh()
    {
        Temperature = NvApi.GetGpuTemperature(Handle) is { } t ? $"{t} °C" : "n/a";
        Utilization = NvApi.GetUtilization(Handle) is { } u
            ? $"Graphics {u.Gpu}%   Memory controller {u.FrameBuffer}%   Video engine {u.Video}%"
            : "n/a";

        if (NvApi.GetMemoryInfo(Handle) is { } m && m.DedicatedVideoMemory > 0)
        {
            var totalMb = m.DedicatedVideoMemory / 1024.0;
            var usedMb = (m.DedicatedVideoMemory - m.CurAvailableDedicatedVideoMemory) / 1024.0;
            Memory = $"{usedMb:N0} MB used of {totalMb:N0} MB dedicated";
            MemoryPercent = usedMb / totalMb * 100;
        }
    }
}

public sealed partial class SystemInfoViewModel : ViewModelBase
{
    public ObservableCollection<GpuViewModel> Gpus { get; } = [];

    [ObservableProperty]
    public partial string DriverVersion { get; set; } = "n/a";

    [ObservableProperty]
    public partial string DriverBranch { get; set; } = "n/a";

    public string OperatingSystem { get; } = System.Runtime.InteropServices.RuntimeInformation.OSDescription;

    public void Initialize() => Run(() =>
    {
        var (version, branch) = NvApi.GetDriverVersion();
        DriverVersion = $"{version / 100}.{version % 100:D2}";
        DriverBranch = branch;
        foreach (var gpu in NvApi.EnumPhysicalGpus())
            Gpus.Add(new GpuViewModel(gpu, NvApi.GetGpuName(gpu)));
        Refresh();
    }, "Query system information");

    public void Refresh()
    {
        foreach (var gpu in Gpus) gpu.Refresh();
    }
}
