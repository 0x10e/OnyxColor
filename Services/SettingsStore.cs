using System.IO;
using System.Text.Json;
using OnyxColor.Models;

namespace OnyxColor.Services;

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string SettingsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OnyxColor");

    public static string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                string json = File.ReadAllText(SettingsFilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    loaded.Profile ??= new ColorProfile();
                    loaded.CustomPresets ??= [];
                    loaded.GameRules ??= [];
                    loaded.PresetHotkeys ??= new Dictionary<string, HotkeyBinding>(StringComparer.OrdinalIgnoreCase);
                    loaded.HotkeyToggleActive ??= new HotkeyBinding { Modifiers = 3, VirtualKey = 0x56 };
                    loaded.HotkeyCyclePreset ??= new HotkeyBinding { Modifiers = 3, VirtualKey = 0x50 };
                    loaded.HotkeyVibranceUp ??= new HotkeyBinding { Modifiers = 3, VirtualKey = 0x26 };
                    loaded.HotkeyVibranceDown ??= new HotkeyBinding { Modifiers = 3, VirtualKey = 0x28 };
                    loaded.HotkeyReset ??= new HotkeyBinding { Modifiers = 3, VirtualKey = 0x52 };
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to clean defaults if config file is damaged
        }

        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            string tmpPath = SettingsFilePath + ".tmp";
            string json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(tmpPath, json);
            File.Move(tmpPath, SettingsFilePath, overwrite: true);
        }
        catch
        {
            // Ignore transient IO failures
        }
    }

    public static void ExportPreset(NamedPreset preset, string filePath)
    {
        var exportCopy = new NamedPreset
        {
            Name = preset.Name,
            Subtitle = string.IsNullOrWhiteSpace(preset.Subtitle) ? "Dışa aktarılan profil" : preset.Subtitle,
            Category = preset.Category,
            IsBuiltIn = false,
            Profile = preset.Profile.Clone()
        };
        File.WriteAllText(filePath, JsonSerializer.Serialize(exportCopy, JsonOptions));
    }

    public static NamedPreset? ImportPreset(string filePath)
    {
        try
        {
            string json = File.ReadAllText(filePath);
            var preset = JsonSerializer.Deserialize<NamedPreset>(json, JsonOptions);
            if (preset is not null && preset.Profile is not null)
            {
                if (string.IsNullOrWhiteSpace(preset.Name))
                    preset.Name = Path.GetFileNameWithoutExtension(filePath);
                preset.IsBuiltIn = false;
                return preset;
            }

            // Also accept raw ColorProfile JSON
            var rawProfile = JsonSerializer.Deserialize<ColorProfile>(json, JsonOptions);
            if (rawProfile is not null)
            {
                return new NamedPreset
                {
                    Name = Path.GetFileNameWithoutExtension(filePath),
                    Subtitle = "İçe aktarılan profil",
                    Category = "Özel",
                    IsBuiltIn = false,
                    Profile = rawProfile
                };
            }
        }
        catch
        {
            // Invalid JSON
        }
        return null;
    }
}
