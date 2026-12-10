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
    public bool GameAutoSwitchEnabled { get; set; } = true;
    public bool ShowGameOsdToast { get; set; } = true;
    public string DesktopPresetName { get; set; } = "Default";
    public string Language { get; set; } = "auto";
    public bool HasPerformedInitialGameScan { get; set; } = false;
    public string? TargetDisplayDevice { get; set; } = null; // null = All Monitors
    public string ActivePresetName { get; set; } = "Default";
    public ColorProfile Profile { get; set; } = new();
    public List<NamedPreset> CustomPresets { get; set; } = [];
    public List<GameProfileRule> GameRules { get; set; } = [];
}
