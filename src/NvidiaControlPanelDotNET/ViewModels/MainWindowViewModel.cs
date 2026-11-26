using NvidiaControlPanelDotNET.Native;

namespace NvidiaControlPanelDotNET.ViewModels;

public sealed class MainWindowViewModel : IDisposable
{
    /// <summary>Index of the Installation tab in MainWindow.axaml.</summary>
    private const int InstallationTab = 5;

    public MainWindowViewModel()
    {
        Setup.Initialize();
        Developer.Initialize();
        Resolution.Initialize();
        DisplayColor.Initialize();
        if (NvApi.IsAvailable)
        {
            SystemInfo.Initialize();
            Manage3D.Initialize();
        }

        // The release ships the same exe as Installer_NvidiaControlPanelDotNET_<version>.exe: open on Installation and install.
        if (Program.IsInstallerLaunch)
        {
            SelectedTab = InstallationTab;
            if (IsElevated) Setup.InstallCommand.Execute(null);
        }
    }

    public int SelectedTab { get; set; }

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
