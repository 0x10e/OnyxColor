namespace OnyxColor.Models;

public static class PresetLibrary
{
    public static List<NamedPreset> GetBuiltInPresets() =>
    [
        new NamedPreset
        {
            Name = "Default",
            Subtitle = "Neutral D65 reference",
            Category = "General",
            IsBuiltIn = true,
            Profile = new ColorProfile()
        },
        new NamedPreset
        {
            Name = "CS2 / Valorant",
            Subtitle = "220% Vibrance + Black Equalizer",
            Category = "Gaming",
            IsBuiltIn = true,
            Profile = new ColorProfile
            {
                DigitalVibrance = 220,
                Contrast = 112,
                Brightness = 3,
                Gamma = 1.14,
                ShadowBoost = 22,
                SCurveContrast = 8
            }
        },
        new NamedPreset
        {
            Name = "PUBG / Tarkov",
            Subtitle = "Shadow clarity & enemy visibility",
            Category = "Gaming",
            IsBuiltIn = true,
            Profile = new ColorProfile
            {
                DigitalVibrance = 175,
                ExposureEv = 0.12,
                Contrast = 108,
                Gamma = 1.22,
                ShadowBoost = 28,
                BlackLevel = 4
            }
        },
        new NamedPreset
        {
            Name = "Apex / CoD",
            Subtitle = "200% Vibrance + crisp contrast",
            Category = "Gaming",
            IsBuiltIn = true,
            Profile = new ColorProfile
            {
                DigitalVibrance = 200,
                Contrast = 110,
                Gamma = 1.08,
                ShadowBoost = 16,
                SCurveContrast = 10
            }
        },
        new NamedPreset
        {
            Name = "Ultra 300%",
            Subtitle = "Maximum saturation mode",
            Category = "Gaming",
            IsBuiltIn = true,
            Profile = new ColorProfile
            {
                DigitalVibrance = 300,
                Contrast = 108,
                Gamma = 1.04,
                ShadowBoost = 10
            }
        },
        new NamedPreset
        {
            Name = "Cinema",
            Subtitle = "Warm D65 filmic S-curve",
            Category = "Media",
            IsBuiltIn = true,
            Profile = new ColorProfile
            {
                DigitalVibrance = 118,
                Contrast = 110,
                Brightness = -2,
                Gamma = 0.94,
                SCurveContrast = 14,
                TemperatureKelvin = 6000
            }
        },
        new NamedPreset
        {
            Name = "Night",
            Subtitle = "Warm blue-light comfort",
            Category = "Comfort",
            IsBuiltIn = true,
            Profile = new ColorProfile
            {
                DigitalVibrance = 92,
                Brightness = -6,
                Contrast = 96,
                TemperatureKelvin = 3900,
                BlueLightFilter = 35
            }
        },
        new NamedPreset
        {
            Name = "OLED",
            Subtitle = "Low eye-strain dark read",
            Category = "Comfort",
            IsBuiltIn = true,
            Profile = new ColorProfile
            {
                DigitalVibrance = 85,
                Brightness = -10,
                Contrast = 92,
                Gamma = 0.95,
                TemperatureKelvin = 4800,
                BlueLightFilter = 20
            }
        },
        new NamedPreset
        {
            Name = "Mono",
            Subtitle = "Rec.709 grayscale",
            Category = "Filter",
            IsBuiltIn = true,
            Profile = new ColorProfile
            {
                Contrast = 108,
                FilterMode = ColorFilterMode.Grayscale
            }
        }
    ];

    public static List<GameProfileRule> GetDefaultGameTemplates() =>
    [
        new GameProfileRule { GameName = "Counter-Strike 2", ProcessName = "cs2.exe", PresetName = "CS2 / Valorant", Enabled = true },
        new GameProfileRule { GameName = "VALORANT", ProcessName = "VALORANT-Win64-Shipping.exe", PresetName = "CS2 / Valorant", Enabled = true },
        new GameProfileRule { GameName = "Apex Legends", ProcessName = "r5apex.exe", PresetName = "Apex / CoD", Enabled = true },
        new GameProfileRule { GameName = "PUBG: Battlegrounds", ProcessName = "TslGame.exe", PresetName = "PUBG / Tarkov", Enabled = true },
        new GameProfileRule { GameName = "Escape from Tarkov", ProcessName = "EscapeFromTarkov.exe", PresetName = "PUBG / Tarkov", Enabled = true },
        new GameProfileRule { GameName = "Fortnite", ProcessName = "FortniteClient-Win64-Shipping.exe", PresetName = "Apex / CoD", Enabled = true },
        new GameProfileRule { GameName = "Call of Duty", ProcessName = "cod.exe", PresetName = "Apex / CoD", Enabled = true },
        new GameProfileRule { GameName = "Rainbow Six Siege", ProcessName = "RainbowSix.exe", PresetName = "PUBG / Tarkov", Enabled = true },
        new GameProfileRule { GameName = "Rust", ProcessName = "RustClient.exe", PresetName = "PUBG / Tarkov", Enabled = true },
        new GameProfileRule { GameName = "League of Legends", ProcessName = "League of Legends.exe", PresetName = "Apex / CoD", Enabled = false }
    ];
}
