using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NvidiaControlPanelDotNET.Native;

namespace NvidiaControlPanelDotNET.ViewModels;

public sealed record Choice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

public sealed record ResolutionChoice(uint Width, uint Height)
{
    public string Label => $"{Width} × {Height}";
    public override string ToString() => Label;
}

/// <summary>"Display > Change resolution" (+ rotation): GDI mode switching and NVIDIA output color.</summary>
public sealed partial class ResolutionViewModel : ViewModelBase
{
    private const int ConfirmSeconds = 15;
    private List<DisplayMode> _modes = [];
    private (DisplayMode Mode, uint Orientation)? _previous;
    private readonly DispatcherTimer _confirmTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private uint? _nvDisplayId;

    public ResolutionViewModel()
    {
        _confirmTimer.Tick += (_, _) =>
        {
            if (--ConfirmRemaining <= 0) RevertMode();
        };
    }

    public ObservableCollection<GdiDisplay> Displays { get; } = [];
    public ObservableCollection<ResolutionChoice> Resolutions { get; } = [];
    public ObservableCollection<Choice<uint>> RefreshRates { get; } = [];

    public IReadOnlyList<Choice<uint>> Orientations { get; } =
    [
        new(0, "Landscape"),
        new(1, "Portrait"),
        new(2, "Landscape (flipped)"),
        new(3, "Portrait (flipped)"),
    ];

    public IReadOnlyList<Choice<NvColorFormat>> ColorFormats { get; } =
    [
        new(NvColorFormat.Rgb, "RGB"),
        new(NvColorFormat.Ycbcr422, "YCbCr422"),
        new(NvColorFormat.Ycbcr444, "YCbCr444"),
        new(NvColorFormat.Ycbcr420, "YCbCr420"),
    ];

    public IReadOnlyList<Choice<NvBpc>> ColorDepths { get; } =
    [
        new(NvBpc.Bpc6, "6 bpc"),
        new(NvBpc.Bpc8, "8 bpc"),
        new(NvBpc.Bpc10, "10 bpc"),
        new(NvBpc.Bpc12, "12 bpc"),
        new(NvBpc.Bpc16, "16 bpc"),
    ];

    public IReadOnlyList<Choice<NvDynamicRange>> DynamicRanges { get; } =
    [
        new(NvDynamicRange.Full, "Full"),
        new(NvDynamicRange.Limited, "Limited"),
    ];

    [ObservableProperty]
    public partial GdiDisplay? SelectedDisplay { get; set; }

    [ObservableProperty]
    public partial ResolutionChoice? SelectedResolution { get; set; }

    [ObservableProperty]
    public partial Choice<uint>? SelectedRefreshRate { get; set; }

    [ObservableProperty]
    public partial Choice<uint>? SelectedOrientation { get; set; }

    [ObservableProperty]
    public partial string CurrentMode { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasNvidiaColor { get; private set; }

    /// <summary>NVCP "Use NVIDIA color settings" (true) vs "Use default color settings" (driver picks best).</summary>
    [ObservableProperty]
    public partial bool UseNvidiaColorSettings { get; set; }

    [ObservableProperty]
    public partial Choice<NvColorFormat>? SelectedColorFormat { get; set; }

    [ObservableProperty]
    public partial Choice<NvBpc>? SelectedColorDepth { get; set; }

    [ObservableProperty]
    public partial Choice<NvDynamicRange>? SelectedDynamicRange { get; set; }

    [ObservableProperty]
    public partial string DesktopColorDepth { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirming))]
    public partial int ConfirmRemaining { get; private set; }

    public bool IsConfirming => ConfirmRemaining > 0;

    public void Initialize() => Run(() =>
    {
        Displays.Clear();
        foreach (var d in Win32Display.EnumDisplays()) Displays.Add(d);
        SelectedDisplay = Displays.FirstOrDefault(d => d.IsPrimary) ?? Displays.FirstOrDefault();
    }, "Enumerate displays");

    partial void OnSelectedDisplayChanged(GdiDisplay? value)
    {
        if (value is not null) Run(() => Load(value), "Read display mode");
    }

    private void Load(GdiDisplay display)
    {
        _modes = Win32Display.EnumModes(display.DeviceName);
        var (current, orientation) = Win32Display.GetCurrent(display.DeviceName);
        CurrentMode = $"{current.Width} × {current.Height} @ {current.Frequency} Hz, {Orientations[(int)orientation].Label}";

        Resolutions.Clear();
        foreach (var r in _modes.Select(m => new ResolutionChoice(m.Width, m.Height)).Distinct())
            Resolutions.Add(r);
        SelectedResolution = Resolutions.FirstOrDefault(r => r.Width == current.Width && r.Height == current.Height);
        SelectedRefreshRate = RefreshRates.FirstOrDefault(r => r.Value == current.Frequency);
        SelectedOrientation = Orientations[(int)orientation];

        _nvDisplayId = NvApi.IsAvailable ? NvApi.GetDisplayId(display.DeviceName) : null;
        var color = _nvDisplayId is { } id ? NvApi.GetColorData(id) : null;
        HasNvidiaColor = color is not null;
        if (color is { } c)
        {
            UseNvidiaColorSettings = c.SelectionPolicy == NvColorSelectionPolicy.User;
            SelectedColorFormat = ColorFormats.FirstOrDefault(f => f.Value == c.ColorFormat) ?? ColorFormats[0];
            SelectedColorDepth = ColorDepths.FirstOrDefault(f => f.Value == c.Bpc) ?? ColorDepths[1];
            SelectedDynamicRange = DynamicRanges.FirstOrDefault(f => f.Value == c.DynamicRange) ?? DynamicRanges[0];
            DesktopColorDepth = c.DesktopDepth switch
            {
                1 => "Highest (32-bit)",
                2 => "10 bpc (HDR / 30-bit)",
                3 => "16 bpc float (HDR / scRGB)",
                _ => "Highest (32-bit)",
            };
        }
    }

    partial void OnSelectedResolutionChanged(ResolutionChoice? value)
    {
        var keep = SelectedRefreshRate?.Value;
        RefreshRates.Clear();
        if (value is null) return;
        foreach (var hz in _modes.Where(m => m.Width == value.Width && m.Height == value.Height).Select(m => m.Frequency).Distinct())
            RefreshRates.Add(new Choice<uint>(hz, $"{hz} Hz"));
        SelectedRefreshRate = RefreshRates.FirstOrDefault(r => r.Value == keep) ?? RefreshRates.FirstOrDefault();
    }

    [RelayCommand]
    private void ApplyMode()
    {
        if (SelectedDisplay is not { } d || SelectedResolution is not { } r || SelectedRefreshRate is not { } hz || SelectedOrientation is not { } o)
            return;
        Run(() =>
        {
            var before = Win32Display.GetCurrent(d.DeviceName);
            if (before.Mode.Width == r.Width && before.Mode.Height == r.Height && before.Mode.Frequency == hz.Value && before.Orientation == o.Value)
                return;
            Win32Display.SetMode(d.DeviceName, r.Width, r.Height, hz.Value, o.Value);
            _previous = before;
            ConfirmRemaining = ConfirmSeconds;
            _confirmTimer.Start();
            Load(d);
        }, "Change resolution");
    }

    [RelayCommand]
    private void KeepMode()
    {
        _confirmTimer.Stop();
        _previous = null;
        ConfirmRemaining = 0;
    }

    [RelayCommand]
    private void RevertMode()
    {
        _confirmTimer.Stop();
        ConfirmRemaining = 0;
        if (SelectedDisplay is not { } d || _previous is not { } p) return;
        _previous = null;
        Run(() =>
        {
            Win32Display.SetMode(d.DeviceName, p.Mode.Width, p.Mode.Height, p.Mode.Frequency, p.Orientation);
            Load(d);
            Status = "Previous display mode restored.";
        }, "Revert resolution");
    }

    [RelayCommand]
    private void ApplyColor()
    {
        if (_nvDisplayId is not { } id || SelectedDisplay is not { } d) return;
        Run(() =>
        {
            if (UseNvidiaColorSettings)
            {
                NvApi.SetColorData(id,
                    SelectedColorFormat?.Value ?? NvColorFormat.Rgb,
                    SelectedDynamicRange?.Value ?? NvDynamicRange.Full,
                    SelectedColorDepth?.Value ?? NvBpc.Bpc8,
                    NvColorSelectionPolicy.User);
            }
            else
            {
                NvApi.SetColorData(id, NvColorFormat.Auto, NvDynamicRange.Auto, NvBpc.Default, NvColorSelectionPolicy.BestQuality);
            }

            Load(d);
            Status = "Output color settings applied.";
        }, "Apply output color");
    }
}
