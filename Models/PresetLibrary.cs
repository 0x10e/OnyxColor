namespace OnyxColor.Models;

public static class PresetLibrary
{
    /// <summary>
    /// Neutral, universal color modes — never hardcodes vendor or specific game names.
    /// </summary>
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
            Name = "Vivid",
            Subtitle = "175% Vibrance · Crisp contrast",
            Category = "Color",
            IsBuiltIn = true,
            Profile = new ColorProfile
            {
                DigitalVibrance = 175,
                Contrast = 108,
                Gamma = 1.05,
                DarkAreaBoost = 15
            }
        },
        new NamedPreset
        {
            Name = "Ultra Vivid",
            Subtitle = "260% Vibrance · High punch",
            Category = "Color",
            IsBuiltIn = true,
            Profile = new ColorProfile
            {
                DigitalVibrance = 260,
                Contrast = 110,
                Gamma = 1.08,
                DarkAreaBoost = 25,
                SCurveContrast = 8
            }
        },
        new NamedPreset
        {
            Name = "Dark Boost",
            Subtitle = "Adaptive dark-scene visibility",
            Category = "Visibility",
            IsBuiltIn = true,
            Profile = new ColorProfile
            {
                DigitalVibrance = 145,
                Gamma = 1.12,
                DarkAreaBoost = 40,
                DarkAreaRange = 50,
                AdaptiveDarkBoost = true,
                AdaptiveDarkMax = 75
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
                Contrast = 108,
                Brightness = -2,
                Gamma = 0.94,
                SCurveContrast = 14,
                TemperatureKelvin = 6000
            }
        },
        new NamedPreset
        {
            Name = "Night Comfort",
            Subtitle = "Warm blue-light shield",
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
}
