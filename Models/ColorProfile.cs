using System.Text.Json.Serialization;

namespace OnyxColor.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ColorFilterMode
{
    None,
    Grayscale,
    Invert,
    Sepia,
    EnemyHighlight,
    ProtanopiaAssist,
    DeuteranopiaAssist,
    TritanopiaAssist
}

public sealed class HotkeyBinding
{
    public uint Modifiers { get; set; } // Win32 MOD_ALT(1) | MOD_CONTROL(2) | MOD_SHIFT(4)
    public uint VirtualKey { get; set; } // Win32 VK_* code (0 = unbound)

    [JsonIgnore]
    public bool IsBound => VirtualKey != 0;

    public string FormatDisplay()
    {
        if (!IsBound) return string.Empty;
        var parts = new List<string>();
        if ((Modifiers & 0x0002) != 0) parts.Add("Ctrl");
        if ((Modifiers & 0x0001) != 0) parts.Add("Alt");
        if ((Modifiers & 0x0004) != 0) parts.Add("Shift");
        parts.Add(FormatVirtualKey(VirtualKey));
        return string.Join(" + ", parts);
    }

    public static string FormatVirtualKey(uint vk)
    {
        if (vk is >= 0x30 and <= 0x39) return ((char)vk).ToString();
        if (vk is >= 0x41 and <= 0x5A) return ((char)vk).ToString();
        if (vk is >= 0x70 and <= 0x7B) return $"F{vk - 0x6F}";
        if (vk is >= 0x60 and <= 0x69) return $"Num{vk - 0x60}";
        return vk switch
        {
            0x26 => "↑",
            0x28 => "↓",
            0x25 => "←",
            0x27 => "→",
            0x20 => "Space",
            0x2D => "Ins",
            0x2E => "Del",
            0x24 => "Home",
            0x23 => "End",
            0x21 => "PgUp",
            0x22 => "PgDn",
            0xC0 => "~",
            0xBD => "-",
            0xBB => "=",
            0xDB => "[",
            0xDD => "]",
            _ => $"Key(0x{vk:X2})"
        };
    }

    public HotkeyBinding Clone() => new() { Modifiers = Modifiers, VirtualKey = VirtualKey };
}

public sealed class ColorProfile
{
    // Core Color & Digital Vibrance
    public double DigitalVibrance { get; set; } = 100.0;   // 0..300% (100 = neutral)
    public double ExposureEv { get; set; } = 0.0;          // -1.0..+1.0 EV
    public double Brightness { get; set; } = 0.0;          // -50..+50
    public double Contrast { get; set; } = 100.0;          // 50..200
    public double Gamma { get; set; } = 1.0;               // 0.40..2.80 (16-bit hardware LUT)
    public double Hue { get; set; } = 0.0;                 // -180..+180 deg
    public double TemperatureKelvin { get; set; } = 6500;  // 2500..10000 K
    public double Tint { get; set; } = 0.0;                // -50..+50

    // Unified Dark-Area Brightening (Hardware 16-bit LUT Black Equalizer + Adaptive Auto Mode)
    public double DarkAreaBoost { get; set; } = 0.0;          // 0..100% manual dark-area lift
    public double DarkAreaRange { get; set; } = 44.0;         // 15..75% shadow reach range
    public bool AdaptiveDarkBoost { get; set; } = false;      // Automatic real-time dark-scene brightening
    public double AdaptiveDarkMax { get; set; } = 65.0;       // 15..100% max strength when adaptive mode is active

    // Per-Channel RGB Gamma (Hardware 1D LUT)
    public double RedGamma { get; set; } = 1.0;
    public double GreenGamma { get; set; } = 1.0;
    public double BlueGamma { get; set; } = 1.0;

    // Per-Channel RGB Gain & Offset (DWM GPU Matrix)
    public double RedGain { get; set; } = 100.0;
    public double GreenGain { get; set; } = 100.0;
    public double BlueGain { get; set; } = 100.0;

    public double RedOffset { get; set; } = 0.0;
    public double GreenOffset { get; set; } = 0.0;
    public double BlueOffset { get; set; } = 0.0;

    // Tone Curve (Hardware 1D LUT)
    public double BlackLevel { get; set; } = 0.0;             // -20..+20%
    public double WhiteLevel { get; set; } = 100.0;           // 70..100%
    public double SCurveContrast { get; set; } = 0.0;         // -30..+30 filmic S-curve

    // Eye Care & Filters (DWM GPU Matrix)
    public double BlueLightFilter { get; set; } = 0.0;        // 0..100%
    public ColorFilterMode FilterMode { get; set; } = ColorFilterMode.None;

    public ColorProfile Clone() => (ColorProfile)MemberwiseClone();

    public void ResetToDefault()
    {
        DigitalVibrance = 100.0;
        ExposureEv = 0.0;
        Brightness = 0.0;
        Contrast = 100.0;
        Gamma = 1.0;
        Hue = 0.0;
        TemperatureKelvin = 6500.0;
        Tint = 0.0;
        DarkAreaBoost = 0.0;
        DarkAreaRange = 44.0;
        AdaptiveDarkBoost = false;
        AdaptiveDarkMax = 65.0;
        RedGamma = 1.0;
        GreenGamma = 1.0;
        BlueGamma = 1.0;
        RedGain = 100.0;
        GreenGain = 100.0;
        BlueGain = 100.0;
        RedOffset = 0.0;
        GreenOffset = 0.0;
        BlueOffset = 0.0;
        BlackLevel = 0.0;
        WhiteLevel = 100.0;
        SCurveContrast = 0.0;
        BlueLightFilter = 0.0;
        FilterMode = ColorFilterMode.None;
    }

    public bool IsLutIdentity()
    {
        return Math.Abs(Gamma - 1.0) < 0.005
            && Math.Abs(RedGamma - 1.0) < 0.005
            && Math.Abs(GreenGamma - 1.0) < 0.005
            && Math.Abs(BlueGamma - 1.0) < 0.005
            && Math.Abs(DarkAreaBoost) < 0.05
            && !AdaptiveDarkBoost
            && Math.Abs(BlackLevel) < 0.05
            && Math.Abs(WhiteLevel - 100.0) < 0.05
            && Math.Abs(SCurveContrast) < 0.05;
    }
}

public sealed class NamedPreset
{
    public string Name { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string Category { get; set; } = "General";
    public bool IsBuiltIn { get; set; }
    public ColorProfile Profile { get; set; } = new();
}

public sealed class GameProfileRule
{
    public string GameName { get; set; } = string.Empty;
    public string ProcessName { get; set; } = string.Empty;    // e.g., "cs2.exe"
    public string ExecutablePath { get; set; } = string.Empty; // Full path to game .exe
    public string IconPath { get; set; } = string.Empty;       // Optional official artwork/icon file (Steam librarycache / .ico / .png)
    public string Source { get; set; } = "PC";                 // Steam, Epic, Riot, PC
    public string PresetName { get; set; } = string.Empty;
    public bool UseCustomProfile { get; set; } = false;
    public ColorProfile? CustomProfile { get; set; }
    public bool Enabled { get; set; } = false;

    public string NormalizedProcessName =>
        ProcessName.Trim().EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? ProcessName.Trim()[..^4].ToLowerInvariant()
            : ProcessName.Trim().ToLowerInvariant();
}
