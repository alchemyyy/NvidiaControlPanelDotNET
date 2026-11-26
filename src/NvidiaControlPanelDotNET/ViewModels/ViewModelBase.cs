using CommunityToolkit.Mvvm.ComponentModel;
using NvidiaControlPanelDotNET.Native;

namespace NvidiaControlPanelDotNET.ViewModels;

public abstract partial class ViewModelBase : ObservableObject
{
    [ObservableProperty]
    public partial string Status { get; protected set; } = string.Empty;

    [ObservableProperty]
    public partial string? Error { get; protected set; }

    /// <summary>Runs a driver operation and surfaces failures in the page instead of crashing.</summary>
    protected void Run(Action action, string operation)
    {
        try
        {
            Error = null;
            action();
        }
        catch (NvApiException ex) when (ex.Status is NvStatus.InvalidUserPrivilege or NvStatus.AccessDenied)
        {
            Error = $"{operation}: {ex.Message}. Run as administrator to change driver settings.";
        }
        catch (Exception ex)
        {
            Error = $"{operation}: {ex.Message}";
        }
    }
}
