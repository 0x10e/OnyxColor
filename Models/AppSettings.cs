namespace OnyxColor.Models;

public sealed class AppSettings
{
    public bool IsEnabled { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public bool StartMinimized { get; set; } = true;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool RestoreColorsOnExit { get; set; } = true;
    public bool LutGuardEnabled { get; set; } = true;
    public bool GlobalHotkeysEnabled { get; set; } = true;
    public bool AutoCheckUpdates { get; set; } = true;
    public bool AutoInstallUpdates { get; set; } = true;
    public bool GameAutoSwitchEnabled { get; set; } = true;
    public bool OnlyActiveInGames { get; set; } = false;
    public bool ScopeGameColorToWindow { get; set; } = true;
    public bool ShowGameOsdToast { get; set; } = true;
    public string DesktopPresetName { get; set; } = "Default";
    public string Language { get; set; } = "auto";
    public bool HasPerformedInitialGameScan { get; set; } = false;
    public string? TargetDisplayDevice { get; set; } = null;
    public string ActivePresetName { get; set; } = "Default";
    public ColorProfile Profile { get; set; } = new();
    public List<NamedPreset> CustomPresets { get; set; } = [];
    public List<GameProfileRule> GameRules { get; set; } = [];

    // Customizable Global Action Hotkeys (MOD_ALT=1, MOD_CONTROL=2, MOD_SHIFT=4)
    public HotkeyBinding HotkeyToggleActive { get; set; } = new() { Modifiers = 3, VirtualKey = 0x56 }; // Ctrl+Alt+V
    public HotkeyBinding HotkeyCyclePreset { get; set; } = new() { Modifiers = 3, VirtualKey = 0x50 };  // Ctrl+Alt+P
    public HotkeyBinding HotkeyVibranceUp { get; set; } = new() { Modifiers = 3, VirtualKey = 0x26 };   // Ctrl+Alt+Up
    public HotkeyBinding HotkeyVibranceDown { get; set; } = new() { Modifiers = 3, VirtualKey = 0x28 }; // Ctrl+Alt+Down
    public HotkeyBinding HotkeyReset { get; set; } = new() { Modifiers = 3, VirtualKey = 0x52 };        // Ctrl+Alt+R

    // Custom Hotkey per Color Mode / Preset Name (e.g., "Default" -> Alt+1, "Dark Boost" -> Alt+2)
    public Dictionary<string, HotkeyBinding> PresetHotkeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Saved hardware DDC/CI backups per monitor device name (e.g. \\.\DISPLAY1)
    public Dictionary<string, MonitorHardwareBackup> MonitorHardwareBackups { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class MonitorHardwareBackup
{
    public string DisplayName { get; set; } = string.Empty;
    public uint Brightness { get; set; } = 50;
    public uint Contrast { get; set; } = 50;
    // Complete snapshot of all detected MCCS VCP codes (key = hex code like "10", "12", "16", "18", "1A", "87", "14", "DC", "62")
    public Dictionary<string, uint> VcpValues { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public DateTime CapturedUtc { get; set; } = DateTime.UtcNow;
}
