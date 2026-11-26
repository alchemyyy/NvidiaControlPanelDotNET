using System.Text.Json;
using NvidiaControlPanelDotNET.Native;

namespace NvidiaControlPanelDotNET.Services;

/// <summary>Brightness/contrast (0..100, default 50) and gamma (0.30..2.80, default 1.00) for one channel.</summary>
public sealed class ChannelAdjustment
{
    public double Brightness { get; set; } = 50;
    public double Contrast { get; set; } = 50;
    public double Gamma { get; set; } = 1.0;

    public bool IsDefault => Brightness == 50 && Contrast == 50 && Gamma == 1.0;
}

/// <summary>Persisted "Use NVIDIA settings" desktop color state for one display (keyed by GDI name).</summary>
public sealed class DisplayColorSettings
{
    public ChannelAdjustment Red { get; set; } = new();
    public ChannelAdjustment Green { get; set; } = new();
    public ChannelAdjustment Blue { get; set; } = new();
    public int? DigitalVibrance { get; set; }
    public int? Hue { get; set; }

    /// <summary>NVCP-style curve: gamma, then contrast around mid-grey, then brightness offset.</summary>
    public ushort[] BuildRamp()
    {
        var ramp = new ushort[768];
        Fill(ramp, 0, Red);
        Fill(ramp, 256, Green);
        Fill(ramp, 512, Blue);
        return ramp;
    }

    private static void Fill(ushort[] ramp, int offset, ChannelAdjustment c)
    {
        for (var i = 0; i < 256; i++)
        {
            var v = Math.Pow(i / 255.0, 1.0 / c.Gamma);
            v = (v - 0.5) * (c.Contrast / 50.0) + 0.5 + (c.Brightness - 50) / 100.0;
            ramp[offset + i] = (ushort)Math.Round(Math.Clamp(v, 0, 1) * 65535);
        }
    }

    /// <summary>Pushes every stored value to the hardware. Gamma ramps are per-session, so this runs at logon.</summary>
    public void Apply(string gdiName)
    {
        Win32Display.SetGammaRamp(gdiName, BuildRamp());
        var handle = NvApi.IsAvailable ? NvApi.EnumDisplays().FirstOrDefault(d => d.Name == gdiName).Handle : 0;
        if (handle == 0) return;
        if (DigitalVibrance is { } dvc) NvApi.SetDigitalVibrance(handle, dvc);
        if (Hue is { } hue) NvApi.SetHue(handle, hue);
    }
}

public static class DisplayColorStore
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NvidiaControlPanelDotNET");

    private static string FilePath => Path.Combine(DataDirectory, "display-color.json");

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static Dictionary<string, DisplayColorSettings> Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<Dictionary<string, DisplayColorSettings>>(File.ReadAllText(FilePath), Options) ?? []
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static void Save(Dictionary<string, DisplayColorSettings> all)
    {
        Directory.CreateDirectory(DataDirectory);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(all, Options));
    }

    /// <summary>Reapplies saved settings to every connected display; returns per-display failures.</summary>
    public static List<string> RestoreAll()
    {
        var errors = new List<string>();
        foreach (var (name, settings) in Load())
        {
            try
            {
                settings.Apply(name);
            }
            catch (Exception ex)
            {
                errors.Add($"{name}: {ex.Message}");
            }
        }

        return errors;
    }
}
