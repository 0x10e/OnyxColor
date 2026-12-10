using System.IO;
using System.Text.Json;
using OnyxColor.Models;

namespace OnyxColor.Services;

/// <summary>
/// Persists all OnyxColor configuration cleanly inside %LOCALAPPDATA%\OnyxColor
/// using structured, atomic JSON files (settings.json, profiles.json, games.json, monitor-backups.json),
/// with automatic one-time migration from legacy %APPDATA%\OnyxColor.
/// </summary>
public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string SettingsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OnyxColor");

    public static string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");
    public static string ProfilesFilePath => Path.Combine(SettingsDirectory, "profiles.json");
    public static string GamesFilePath => Path.Combine(SettingsDirectory, "games.json");
    public static string MonitorBackupsFilePath => Path.Combine(SettingsDirectory, "monitor-backups.json");

    private static string LegacyRoamingFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OnyxColor", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);

            // One-time migration from legacy AppData\Roaming\OnyxColor\settings.json
            if (!File.Exists(SettingsFilePath) && File.Exists(LegacyRoamingFilePath))
            {
                var migrated = LoadSingleFile(LegacyRoamingFilePath);
                if (migrated is not null)
                {
                    Normalize(migrated);
                    Save(migrated);
                    return migrated;
                }
            }

            if (File.Exists(SettingsFilePath))
            {
                var loaded = LoadSingleFile(SettingsFilePath);
                if (loaded is not null)
                {
                    // Load organized companion files when present
                    if (File.Exists(ProfilesFilePath))
                    {
                        var profiles = TryDeserialize<List<NamedPreset>>(ProfilesFilePath);
                        if (profiles is not null) loaded.CustomPresets = profiles;
                    }
                    if (File.Exists(GamesFilePath))
                    {
                        var games = TryDeserialize<List<GameProfileRule>>(GamesFilePath);
                        if (games is not null) loaded.GameRules = games;
                    }
                    if (File.Exists(MonitorBackupsFilePath))
                    {
                        var backups = TryDeserialize<Dictionary<string, MonitorHardwareBackup>>(MonitorBackupsFilePath);
                        if (backups is not null)
                            loaded.MonitorHardwareBackups = new Dictionary<string, MonitorHardwareBackup>(backups, StringComparer.OrdinalIgnoreCase);
                    }

                    Normalize(loaded);
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to clean defaults if config file is damaged
        }

        var fresh = new AppSettings();
        Normalize(fresh);
        return fresh;
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);

            // Save organized companion files atomically
            WriteAtomicJson(ProfilesFilePath, settings.CustomPresets);
            WriteAtomicJson(GamesFilePath, settings.GameRules);
            WriteAtomicJson(MonitorBackupsFilePath, settings.MonitorHardwareBackups);

            // Save clean core settings.json without duplicating large lists
            var core = new AppSettings
            {
                IsEnabled = settings.IsEnabled,
                StartWithWindows = settings.StartWithWindows,
                StartMinimized = settings.StartMinimized,
                MinimizeToTrayOnClose = settings.MinimizeToTrayOnClose,
                RestoreColorsOnExit = settings.RestoreColorsOnExit,
                LutGuardEnabled = settings.LutGuardEnabled,
                GlobalHotkeysEnabled = settings.GlobalHotkeysEnabled,
                AutoCheckUpdates = settings.AutoCheckUpdates,
                AutoInstallUpdates = settings.AutoInstallUpdates,
                GameAutoSwitchEnabled = settings.GameAutoSwitchEnabled,
                OnlyActiveInGames = settings.OnlyActiveInGames,
                ScopeGameColorToWindow = settings.ScopeGameColorToWindow,
                ShowGameOsdToast = settings.ShowGameOsdToast,
                DesktopPresetName = settings.DesktopPresetName,
                Language = settings.Language,
                HasPerformedInitialGameScan = settings.HasPerformedInitialGameScan,
                TargetDisplayDevice = settings.TargetDisplayDevice,
                ActivePresetName = settings.ActivePresetName,
                Profile = settings.Profile,
                HotkeyToggleActive = settings.HotkeyToggleActive,
                HotkeyCyclePreset = settings.HotkeyCyclePreset,
                HotkeyVibranceUp = settings.HotkeyVibranceUp,
                HotkeyVibranceDown = settings.HotkeyVibranceDown,
                HotkeyReset = settings.HotkeyReset,
                PresetHotkeys = settings.PresetHotkeys,
                CustomPresets = [],
                GameRules = [],
                MonitorHardwareBackups = new(StringComparer.OrdinalIgnoreCase)
            };

            WriteAtomicJson(SettingsFilePath, core);
        }
        catch
        {
            // Ignore transient IO failures
        }
    }

    private static AppSettings? LoadSingleFile(string path)
    {
        string json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
    }

    private static T? TryDeserialize<T>(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions);
        }
        catch
        {
            return default;
        }
    }

    private static void WriteAtomicJson<T>(string path, T data)
    {
        string tmpPath = path + ".tmp";
        File.WriteAllText(tmpPath, JsonSerializer.Serialize(data, JsonOptions));
        File.Move(tmpPath, path, overwrite: true);
    }

    private static void Normalize(AppSettings loaded)
    {
        loaded.Profile ??= new ColorProfile();
        loaded.CustomPresets ??= [];
        loaded.GameRules ??= [];
        loaded.PresetHotkeys = new Dictionary<string, HotkeyBinding>(
            loaded.PresetHotkeys ?? new Dictionary<string, HotkeyBinding>(),
            StringComparer.OrdinalIgnoreCase);
        loaded.MonitorHardwareBackups = new Dictionary<string, MonitorHardwareBackup>(
            loaded.MonitorHardwareBackups ?? new Dictionary<string, MonitorHardwareBackup>(),
            StringComparer.OrdinalIgnoreCase);
        loaded.HotkeyToggleActive ??= new HotkeyBinding { Modifiers = 3, VirtualKey = 0x56 };
        loaded.HotkeyCyclePreset ??= new HotkeyBinding { Modifiers = 3, VirtualKey = 0x50 };
        loaded.HotkeyVibranceUp ??= new HotkeyBinding { Modifiers = 3, VirtualKey = 0x26 };
        loaded.HotkeyVibranceDown ??= new HotkeyBinding { Modifiers = 3, VirtualKey = 0x28 };
        loaded.HotkeyReset ??= new HotkeyBinding { Modifiers = 3, VirtualKey = 0x52 };
    }

    public static void ExportPreset(NamedPreset preset, string filePath)
    {
        var exportCopy = new NamedPreset
        {
            Name = preset.Name,
            Subtitle = string.IsNullOrWhiteSpace(preset.Subtitle) ? "Exported Profile" : preset.Subtitle,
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

            var rawProfile = JsonSerializer.Deserialize<ColorProfile>(json, JsonOptions);
            if (rawProfile is not null)
            {
                return new NamedPreset
                {
                    Name = Path.GetFileNameWithoutExtension(filePath),
                    Subtitle = "Imported Profile",
                    Category = "Custom",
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
