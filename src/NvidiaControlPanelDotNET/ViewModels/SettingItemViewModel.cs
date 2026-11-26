using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NvidiaControlPanelDotNET.Native;
using NvidiaControlPanelDotNET.Services;

namespace NvidiaControlPanelDotNET.ViewModels;

public sealed record SettingGroupHeader(string Title);

public sealed partial class SettingItemViewModel : ObservableObject
{
    private readonly uint _loadedDword;
    private readonly string _loadedText;
    private bool _suppress;

    public SettingItemViewModel(SettingDefinition definition, DrsSettingState? state, bool isBaseProfile)
    {
        Definition = definition;
        Options = new ObservableCollection<SettingOption>(definition.Options);
        IsString = (state?.Type ?? definition.Type) == NvdrsSettingType.WString;
        IsBinary = (state?.Type ?? definition.Type) == NvdrsSettingType.Binary;

        _loadedDword = state?.Dword ?? definition.DefaultDword;
        _loadedText = state is null ? definition.DefaultText : state.Text;

        (Source, IsUserDefined) = state switch
        {
            null => ("Driver default", false),
            { Location: NvdrsSettingLocation.Current, IsCurrentPredefined: true } => ("NVIDIA predefined", false),
            { Location: NvdrsSettingLocation.Current } => (isBaseProfile ? "Global (user)" : "Program (user)", true),
            { Location: NvdrsSettingLocation.Global or NvdrsSettingLocation.Base } => ("Use global setting", false),
            _ => ("Driver default", false),
        };
        _suppress = true;
        SetDwordCore(_loadedDword);
        TextValue = _loadedText;
        _suppress = false;
    }

    public SettingDefinition Definition { get; }
    public ObservableCollection<SettingOption> Options { get; }
    public string Name => Definition.Name;
    public string Source { get; }
    public bool IsUserDefined { get; }
    public bool IsString { get; }
    public bool IsBinary { get; }
    public bool IsDword => !IsString && !IsBinary;

    public string ToolTip =>
        $"{Definition.Name}\nID 0x{Definition.Id:X8}{(Definition.DriverName.Length > 0 ? $" ({Definition.DriverName})" : string.Empty)}\n" +
        $"Default: {(IsString ? Definition.DefaultText : Definition.FormatValue(Definition.DefaultDword))}" +
        (Definition.Description.Length > 0 ? $"\n\n{Definition.Description}" : string.Empty);

    public uint DwordValue { get; private set; }

    [ObservableProperty]
    public partial SettingOption? SelectedOption { get; set; }

    [ObservableProperty]
    public partial string HexValue { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TextValue { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsDirty { get; private set; }

    /// <summary>When set, Apply removes the profile's override instead of writing a value.</summary>
    [ObservableProperty]
    public partial bool PendingRestore { get; private set; }

    partial void OnSelectedOptionChanged(SettingOption? value)
    {
        if (_suppress || value is null) return;
        SetDwordCore(value.Value);
        MarkEdited();
    }

    partial void OnHexValueChanged(string value)
    {
        if (_suppress) return;
        var text = value.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) text = text[2..];
        if (uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsed))
        {
            SetDwordCore(parsed);
            MarkEdited();
        }
        else
        {
            SetDwordCore(DwordValue); // reject, show the last valid value
        }
    }

    partial void OnTextValueChanged(string value)
    {
        if (_suppress) return;
        MarkEdited();
    }

    [RelayCommand]
    private void RestoreDefault()
    {
        _suppress = true;
        SetDwordCore(Definition.DefaultDword);
        TextValue = Definition.DefaultText;
        _suppress = false;
        PendingRestore = true;
        IsDirty = true;
    }

    private void MarkEdited()
    {
        PendingRestore = false;
        IsDirty = IsString ? TextValue != _loadedText : DwordValue != _loadedDword;
    }

    private void SetDwordCore(uint value)
    {
        var wasSuppressed = _suppress;
        _suppress = true;
        DwordValue = value;
        var option = Options.FirstOrDefault(o => o.Value == value);
        if (option is null)
        {
            option = new SettingOption(value, $"0x{value:X8} (custom)");
            Options.Add(option);
        }

        SelectedOption = option;
        HexValue = $"0x{value:X8}";
        _suppress = wasSuppressed;
    }
}
