using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using NvidiaControlPanelDotNET.ViewModels;

namespace NvidiaControlPanelDotNET.Views;

public sealed partial class MainWindow : Window
{
    private readonly DispatcherTimer _sensorTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    public MainWindow()
    {
        InitializeComponent();
        _sensorTimer.Tick += (_, _) => (DataContext as MainWindowViewModel)?.SystemInfo.Refresh();
        Opened += (_, _) => _sensorTimer.Start();
        Closed += (_, _) => _sensorTimer.Stop();
    }

    private async void OnBrowseProgram(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select a program to customize",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Programs") { Patterns = ["*.exe"] }],
        });

        if (files is [var file] && file.TryGetLocalPath() is { } path)
            vm.Manage3D.SelectOrCreateProfileForExecutable(path);
    }
}
