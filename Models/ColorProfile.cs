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

public sealed class ColorProfile
{
    // Core NVIDIA-style + Extended Display Controls
    public double DigitalVibrance { get; set; } = 100.0;   // 0..300% (100 = neutral, 200 = NVIDIA max, 300 = extreme)
    public double ExposureEv { get; set; } = 0.0;          // -1.0..+1.0 EV photographic exposure multiplier
    public double Brightness { get; set; } = 0.0;          // -50..+50 (0 = neutral)
    public double Contrast { get; set; } = 100.0;          // 50..200 (100 = neutral)
    public double Gamma { get; set; } = 1.0;               // 0.40..2.80 (1.00 = neutral, hardware LUT)
    public double Hue { get; set; } = 0.0;                 // -180..+180 degrees
    public double TemperatureKelvin { get; set; } = 6500;  // 2500..10000 K (6500 = neutral D65)
    public double Tint { get; set; } = 0.0;                // -50..+50 (Green <-> Magenta)

    // Per-Channel RGB Gamma (Hardware 1D LUT)
    public double RedGamma { get; set; } = 1.0;            // 0.40..2.80
    public double GreenGamma { get; set; } = 1.0;          // 0.40..2.80
    public double BlueGamma { get; set; } = 1.0;           // 0.40..2.80

    // Per-Channel RGB Gain & Offset (DWM GPU Matrix)
    public double RedGain { get; set; } = 100.0;           // 0..200%
    public double GreenGain { get; set; } = 100.0;         // 0..200%
    public double BlueGain { get; set; } = 100.0;          // 0..200%

    public double RedOffset { get; set; } = 0.0;           // -30..+30%
    public double GreenOffset { get; set; } = 0.0;         // -30..+30%
    public double BlueOffset { get; set; } = 0.0;          // -30..+30%

    // Tone Curve / Black Equalizer (Hardware 1D LUT)
    public double BlackLevel { get; set; } = 0.0;          // -20..+20%
    public double WhiteLevel { get; set; } = 100.0;        // 70..100%
    public double ShadowBoost { get; set; } = 0.0;         // -30..+30 (FPS Black Equalizer)
    public double SCurveContrast { get; set; } = 0.0;      // -30..+30 (Filmic S-Curve in 16-bit LUT)

    // Eye Care & Filters (DWM GPU Matrix)
    public double BlueLightFilter { get; set; } = 0.0;     // 0..100%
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
        ShadowBoost = 0.0;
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
            && Math.Abs(BlackLevel) < 0.05
            && Math.Abs(WhiteLevel - 100.0) < 0.05
            && Math.Abs(ShadowBoost) < 0.05
            && Math.Abs(SCurveContrast) < 0.05;
    }
}

public sealed class NamedPreset
{
    public string Name { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string Category { get; set; } = "Genel";
    public bool IsBuiltIn { get; set; }
    public ColorProfile Profile { get; set; } = new();
}

public sealed class GameProfileRule
{
    public string GameName { get; set; } = string.Empty;
    public string ProcessName { get; set; } = string.Empty;    // e.g., "cs2.exe"
    public string ExecutablePath { get; set; } = string.Empty; // Full path for real icon extraction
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
