using System.Globalization;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using NvidiaControlPanelDotNET.Native;

namespace NvidiaControlPanelDotNET.Services;

public sealed record SettingOption(uint Value, string Label)
{
    public override string ToString() => Label;
}

public sealed class SettingDefinition
{
    public required uint Id { get; init; }
    public string Name { get; set; } = string.Empty;
    public string DriverName { get; set; } = string.Empty;
    public string Group { get; set; } = UnknownGroup;
    public string Description { get; set; } = string.Empty;
    public NvdrsSettingType Type { get; set; } = NvdrsSettingType.Dword;
    public uint DefaultDword { get; set; }
    public string DefaultText { get; set; } = string.Empty;
    public bool IsHidden { get; set; }
    public bool IsDocumented { get; set; }
    public List<SettingOption> Options { get; } = [];

    public const string UnknownGroup = "99 - Unknown (driver internal)";

    public string FormatValue(uint value)
    {
        foreach (var o in Options)
            if (o.Value == value) return o.Label;
        return $"0x{value:X8}";
    }
}

/// <summary>
/// Union of the settings the installed driver advertises and the names curated by
/// NVIDIA Profile Inspector (Reference.xml, CustomSettingNames.xml; MIT licence).
/// </summary>
public static unsafe class SettingCatalog
{
    public static IReadOnlyList<SettingDefinition> Load()
    {
        var defs = new Dictionary<uint, SettingDefinition>();
        LoadDriverSettings(defs);
        ApplyXml(defs, "Reference.xml", curated: false);
        ApplyXml(defs, "CustomSettingNames.xml", curated: true);

        foreach (var d in defs.Values)
        {
            if (string.IsNullOrWhiteSpace(d.Name))
                d.Name = string.IsNullOrEmpty(d.DriverName) ? $"0x{d.Id:X8}" : d.DriverName;
            if (d.Type == NvdrsSettingType.Dword && d.Options.All(o => o.Value != d.DefaultDword))
                d.Options.Insert(0, new SettingOption(d.DefaultDword, $"0x{d.DefaultDword:X8}"));
        }

        return defs.Values
            .OrderBy(d => d.Group, StringComparer.OrdinalIgnoreCase)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void LoadDriverSettings(Dictionary<uint, SettingDefinition> defs)
    {
        if (NvApi.DrsEnumAvailableSettingIds == null) return;

        uint count = 8192;
        var ids = new uint[count];
        fixed (uint* p = ids)
        {
            if (NvApi.DrsEnumAvailableSettingIds(p, &count) != NvStatus.Ok) return;
        }

        var name = stackalloc char[2048];
        var values = (NvdrsSettingValues*)NativeMemory.Alloc((nuint)sizeof(NvdrsSettingValues));
        try
        {
            for (var i = 0; i < count; i++)
            {
                var def = new SettingDefinition { Id = ids[i] };
                if (NvApi.DrsGetSettingNameFromId != null)
                {
                    name[0] = '\0';
                    if (NvApi.DrsGetSettingNameFromId(ids[i], name) == NvStatus.Ok)
                        def.DriverName = new string(name, 0, NvApi.StringLength(name, 2048));
                }

                if (NvApi.DrsEnumAvailableSettingValues != null)
                {
                    new Span<byte>(values, sizeof(NvdrsSettingValues)).Clear();
                    values->Version = NvdrsSettingValues.Ver;
                    uint max = 100;
                    if (NvApi.DrsEnumAvailableSettingValues(ids[i], &max, values) == NvStatus.Ok)
                    {
                        def.Type = values->SettingType;
                        def.DefaultDword = values->DefaultValue.Dword;
                        if (def.Type == NvdrsSettingType.WString) def.DefaultText = values->DefaultValue.WString;
                        if (def.Type == NvdrsSettingType.Dword)
                        {
                            var raw = (NvdrsSettingUnion*)values->SettingValues;
                            for (var v = 0; v < Math.Min(max, 100u); v++)
                            {
                                var dw = raw[v].Dword;
                                if (def.Options.All(o => o.Value != dw))
                                    def.Options.Add(new SettingOption(dw, $"0x{dw:X8}"));
                            }
                        }
                    }
                }

                defs[def.Id] = def;
            }
        }
        finally
        {
            NativeMemory.Free(values);
        }
    }

    /// <param name="curated">CustomSettingNames.xml is Profile Inspector's curated, user-facing set;
    /// Reference.xml only names internal driver settings, which stay behind "Show undocumented".</param>
    private static void ApplyXml(Dictionary<uint, SettingDefinition> defs, string resource, bool curated)
    {
        using var stream = typeof(SettingCatalog).Assembly.GetManifestResourceStream(resource);
        if (stream is null) return;

        var doc = XDocument.Load(stream);
        foreach (var x in doc.Descendants("CustomSetting"))
        {
            if (!TryParseHex((string?)x.Element("HexSettingID"), out var id)) continue;

            if (!defs.TryGetValue(id, out var def))
                defs[id] = def = new SettingDefinition { Id = id };

            def.IsDocumented |= curated;
            var friendly = Clean((string?)x.Element("UserfriendlyName"));
            if (friendly.Length > 0) def.Name = friendly;
            var group = (string?)x.Element("GroupName");
            if (!string.IsNullOrWhiteSpace(group)) def.Group = group.Trim();
            var description = Clean((string?)x.Element("Description"));
            if (description.Length > 0) def.Description = description;
            if (bool.TryParse((string?)x.Element("Hidden"), out var hidden)) def.IsHidden = hidden;
            if (TryParseHex((string?)x.Element("OverrideDefault"), out var overrideDefault)) def.DefaultDword = overrideDefault;

            foreach (var v in x.Descendants("CustomSettingValue"))
            {
                if (!TryParseHex((string?)v.Element("HexValue"), out var value)) continue;
                var label = Clean((string?)v.Element("UserfriendlyName"));
                if (label.Length == 0) continue;
                var index = def.Options.FindIndex(o => o.Value == value);
                var option = new SettingOption(value, label);
                if (index >= 0) def.Options[index] = option;
                else def.Options.Add(option);
            }
        }
    }

    private static string Clean(string? text) =>
        string.IsNullOrEmpty(text)
            ? string.Empty
            : text.Replace("\\r\\n", "\n").Replace(" (${DlssVersion})", string.Empty).Replace("${DlssVersion}", "installed").Trim();

    private static bool TryParseHex(string? text, out uint value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) text = text[2..];
        return uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
    }
}
