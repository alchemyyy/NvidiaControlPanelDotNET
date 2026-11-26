using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NvidiaControlPanelDotNET.Native;
using NvidiaControlPanelDotNET.Services;

namespace NvidiaControlPanelDotNET.ViewModels;

public enum ColorChannel { All, Red, Green, Blue }

/// <summary>One display on "Adjust desktop color settings".</summary>
public sealed partial class DesktopColorItem : ObservableObject
{
    private readonly DisplayColorViewModel _owner;
    private readonly nint _nvHandle;
    private bool _loading;

    public DesktopColorItem(DisplayColorViewModel owner, GdiDisplay display, DisplayColorSettings? saved)
    {
        _owner = owner;
        Display = display;
        Settings = saved ?? new DisplayColorSettings();
        UseNvidiaSettings = saved is not null;

        _nvHandle = NvApi.IsAvailable ? NvApi.EnumDisplays().FirstOrDefault(d => d.Name == display.DeviceName).Handle : 0;
        if (_nvHandle != 0 && NvApi.GetDigitalVibrance(_nvHandle) is { } dvc)
        {
            HasVibrance = true;
            VibranceMin = dvc.MinLevel;
            VibranceMax = dvc.MaxLevel;
            VibranceDefault = dvc.DefaultLevel;
            _loading = true;
            Vibrance = dvc.CurrentLevel;
            _loading = false;
        }

        if (_nvHandle != 0 && NvApi.GetHue(_nvHandle) is { } hue)
        {
            HasHue = true;
            HueDefault = hue.DefaultAngle;
            _loading = true;
            Hue = hue.CurrentAngle;
            _loading = false;
        }

        LoadChannel();
    }

    public GdiDisplay Display { get; }
    public DisplayColorSettings Settings { get; }
    public string Name => Display.Label;
    public IReadOnlyList<ColorChannel> Channels { get; } = Enum.GetValues<ColorChannel>();

    public bool HasVibrance { get; }
    public int VibranceMin { get; }
    public int VibranceMax { get; }
    public int VibranceDefault { get; }
    public bool HasHue { get; }
    public int HueDefault { get; }

    /// <summary>NVCP: "Use NVIDIA settings" vs "Other applications control color settings".</summary>
    [ObservableProperty]
    public partial bool UseNvidiaSettings { get; set; }

    [ObservableProperty]
    public partial ColorChannel Channel { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BrightnessText))]
    public partial double Brightness { get; set; } = 50;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ContrastText))]
    public partial double Contrast { get; set; } = 50;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GammaText))]
    public partial double Gamma { get; set; } = 1.0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VibranceText))]
    public partial double Vibrance { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HueText))]
    public partial double Hue { get; set; }

    public string BrightnessText => $"{Brightness:0}%";
    public string ContrastText => $"{Contrast:0}%";
    public string GammaText => $"{Gamma:0.00}";
    public string VibranceText => VibranceMax == VibranceMin ? "" : $"{(Vibrance - VibranceMin) * 100 / (VibranceMax - VibranceMin):0}%";
    public string HueText => $"{Hue:0}°";

    partial void OnChannelChanged(ColorChannel value) => LoadChannel();

    private void LoadChannel()
    {
        var c = Channel == ColorChannel.Blue ? Settings.Blue : Channel == ColorChannel.Green ? Settings.Green : Settings.Red;
        _loading = true;
        Brightness = c.Brightness;
        Contrast = c.Contrast;
        Gamma = c.Gamma;
        _loading = false;
    }

    partial void OnBrightnessChanged(double value) => UpdateChannels(c => c.Brightness = Math.Round(value));
    partial void OnContrastChanged(double value) => UpdateChannels(c => c.Contrast = Math.Round(value));
    partial void OnGammaChanged(double value) => UpdateChannels(c => c.Gamma = Math.Round(value, 2));

    private void UpdateChannels(Action<ChannelAdjustment> set)
    {
        if (_loading) return;
        foreach (var c in Channel switch
                 {
                     ColorChannel.Red => [Settings.Red],
                     ColorChannel.Green => [Settings.Green],
                     ColorChannel.Blue => [Settings.Blue],
                     _ => new[] { Settings.Red, Settings.Green, Settings.Blue },
                 })
            set(c);
        UseNvidiaSettings = true;
        Push(() => Win32Display.SetGammaRamp(Display.DeviceName, Settings.BuildRamp()));
    }

    partial void OnVibranceChanged(double value)
    {
        if (_loading) return;
        var level = (int)Math.Round(value);
        Settings.DigitalVibrance = level;
        UseNvidiaSettings = true;
        Push(() => NvApi.SetDigitalVibrance(_nvHandle, level));
    }

    partial void OnHueChanged(double value)
    {
        if (_loading) return;
        var angle = (int)Math.Round(value);
        Settings.Hue = angle;
        UseNvidiaSettings = true;
        Push(() => NvApi.SetHue(_nvHandle, angle));
    }

    partial void OnUseNvidiaSettingsChanged(bool value)
    {
        if (!_loading) _owner.ScheduleSave();
    }

    private void Push(Action apply)
    {
        try
        {
            apply();
            _owner.ClearError();
        }
        catch (Exception ex)
        {
            _owner.ReportError($"{Display.DeviceName}: {ex.Message}");
        }

        _owner.ScheduleSave();
    }

    [RelayCommand]
    private void Restore()
    {
        foreach (var c in new[] { Settings.Red, Settings.Green, Settings.Blue })
        {
            c.Brightness = 50;
            c.Contrast = 50;
            c.Gamma = 1.0;
        }

        LoadChannel();
        Push(() => Win32Display.SetGammaRamp(Display.DeviceName, Settings.BuildRamp()));
        if (HasVibrance) Vibrance = VibranceDefault;
        if (HasHue) Hue = HueDefault;
        Settings.DigitalVibrance = null;
        Settings.Hue = null;
        UseNvidiaSettings = false;
    }
}

public sealed partial class DisplayColorViewModel : ViewModelBase
{
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };

    public DisplayColorViewModel()
    {
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            Save();
        };
    }

    public ObservableCollection<DesktopColorItem> Displays { get; } = [];

    public void Initialize() => Run(() =>
    {
        Displays.Clear();
        var saved = DisplayColorStore.Load();
        foreach (var d in Win32Display.EnumDisplays())
            Displays.Add(new DesktopColorItem(this, d, saved.GetValueOrDefault(d.DeviceName)));
        Status = "Changes apply immediately and are re-applied at every sign-in once installed.";
    }, "Enumerate displays");

    internal void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    internal void ReportError(string message) => Error = message;
    internal void ClearError() => Error = null;

    private void Save() => Run(() =>
    {
        var all = DisplayColorStore.Load();
        foreach (var item in Displays)
        {
            if (item.UseNvidiaSettings) all[item.Display.DeviceName] = item.Settings;
            else all.Remove(item.Display.DeviceName);
        }

        DisplayColorStore.Save(all);
    }, "Save desktop color");
}
