using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NvidiaControlPanelDotNET.Services;

namespace NvidiaControlPanelDotNET.ViewModels;

/// <summary>"Installation" page: installer state and actions.</summary>
public sealed partial class SetupViewModel : ViewModelBase
{
    public ObservableCollection<string> Log { get; } = [];

    [ObservableProperty]
    public partial InstallState? State { get; private set; }

    public string InstallDirectory => Installer.InstallDirectory;

    public void Initialize() => Refresh();

    [RelayCommand]
    private void Refresh() => Run(() => State = Installer.Query(), "Query installation");

    [RelayCommand]
    private void Install() => Run(() =>
    {
        Log.Clear();
        Installer.Install(Log.Add);
        State = Installer.Query();
    }, "Install");

    [RelayCommand]
    private void Uninstall() => Run(() =>
    {
        Log.Clear();
        Installer.Uninstall(Log.Add);
        State = Installer.Query();
    }, "Uninstall");

    [RelayCommand]
    private void SuppressNow() => Run(() =>
    {
        Log.Clear();
        foreach (var line in Installer.SuppressContainer()) Log.Add(line);
        State = Installer.Query();
    }, "Suppress NVDisplay.Container");
}

/// <summary>"Developer > Manage GPU performance counters".</summary>
public sealed partial class DeveloperViewModel : ViewModelBase
{
    private bool _loading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RestrictToAdmins))]
    public partial bool AllowAllUsers { get; set; }

    public bool RestrictToAdmins
    {
        get => !AllowAllUsers;
        set => AllowAllUsers = !value;
    }

    public void Initialize() => Run(() =>
    {
        _loading = true;
        AllowAllUsers = DeveloperSettings.AllUsersCanProfile();
        _loading = false;
    }, "Read GPU performance counter access");

    partial void OnAllowAllUsersChanged(bool value)
    {
        if (_loading) return;
        Run(() =>
        {
            var n = DeveloperSettings.SetAllUsersCanProfile(value);
            Status = $"Saved for {n} NVIDIA adapter(s). Restart the computer for the driver to pick it up.";
        }, "Change GPU performance counter access");
    }
}
