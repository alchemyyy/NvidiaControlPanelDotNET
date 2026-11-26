using NvidiaControlPanelDotNET.Native;

namespace NvidiaControlPanelDotNET.ViewModels;

public sealed class MainWindowViewModel : IDisposable
{
    public MainWindowViewModel()
    {
        Setup.Initialize();
        Developer.Initialize();
        Resolution.Initialize();
        DisplayColor.Initialize();
        if (!NvApi.IsAvailable) return;
        SystemInfo.Initialize();
        Manage3D.Initialize();
    }

    public bool IsAvailable => NvApi.IsAvailable;
    public string? LoadError => NvApi.LoadError;
    public bool IsElevated { get; } = Environment.IsPrivilegedProcess;

    public SystemInfoViewModel SystemInfo { get; } = new();
    public Manage3DViewModel Manage3D { get; } = new();
    public ResolutionViewModel Resolution { get; } = new();
    public DisplayColorViewModel DisplayColor { get; } = new();
    public DeveloperViewModel Developer { get; } = new();
    public SetupViewModel Setup { get; } = new();

    public void Dispose() => Manage3D.Dispose();
}
