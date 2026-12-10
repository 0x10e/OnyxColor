using System.Windows;
using System.Windows.Threading;
using OnyxColor.Engine;
using OnyxColor.Models;
using OnyxColor.Native;
using OnyxColor.Services;
using OnyxColor.UI;

namespace OnyxColor;

/// <summary>
/// Central low-overhead application coordinator linking ColorEngine, GameDetector,
/// Installed Game Scanner, Custom Tray Menu, Global Hotkeys, OSD Toast, Localization, and MainWindow.
/// </summary>
public sealed class AppController : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _saveDebounceTimer;
    private readonly DispatcherTimer _lutGuardTimer;
    private readonly SingleInstanceService _singleInstance = new();
    private readonly HotkeyService _hotkeys = new();
    private readonly GameDetectorService _gameDetector = new();
    private TrayService? _tray;
    private MainWindow? _window;
    private OsdToastWindow? _osdToast;

    private string? _activeAutoGameName;
    private ColorProfile? _savedDesktopProfileBeforeGame;
    private string? _savedDesktopPresetNameBeforeGame;

    // Per-game custom profile editing state
    private GameProfileRule? _editingGameRule;
    private ColorProfile? _desktopSnapshotBeforeEdit;
    private string? _desktopPresetBeforeEdit;

    public AppSettings Settings { get; }
    public ColorEngine Engine { get; }
    public bool IsExiting { get; private set; }
    public string? ActiveAutoGameName => _activeAutoGameName;
    public GameProfileRule? EditingGameRule => _editingGameRule;

    public AppController(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        Settings = SettingsStore.Load();
        Loc.SetLanguage(Settings.Language);
        Settings.StartWithWindows = StartupService.IsEnabled();

        Engine = new ColorEngine(action =>
        {
            if (!_dispatcher.HasShutdownStarted)
                _dispatcher.BeginInvoke(action);
        });

        _saveDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _saveDebounceTimer.Tick += (_, _) =>
        {
            _saveDebounceTimer.Stop();
            SettingsStore.Save(Settings);
        };

        // Lightweight LUT guard so fullscreen games or GPU driver resets cannot override active OnyxColor LUT
        _lutGuardTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _lutGuardTimer.Tick += (_, _) =>
        {
            if (Settings.IsEnabled)
                Engine.ReapplyCurrent();
        };

        Engine.DisplaysChanged += () => _window?.SyncFromController();
        _gameDetector.ForegroundProcessChanged += proc => _dispatcher.BeginInvoke(() => HandleForegroundProcess(proc));
    }

    public bool TryStart(bool startMinimizedArg)
    {
        if (!_singleInstance.Acquire(() => _dispatcher.BeginInvoke(ShowOrActivateWindow)))
            return false;

        // On first launch, scan installed PC games asynchronously so startup stays instant
        if (!Settings.HasPerformedInitialGameScan)
        {
            Settings.HasPerformedInitialGameScan = true;
            _ = Task.Run(GameScannerService.ScanInstalledGames).ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully && t.Result.Count > 0)
                {
                    _dispatcher.BeginInvoke(() =>
                    {
                        MergeScannedGames(t.Result);
                        _window?.SyncFromController();
                    });
                }
            });
        }

        _tray = new TrayService();
        _tray.OpenWindowRequested += () => _dispatcher.BeginInvoke(ToggleWindowVisibility);
        _tray.ToggleActiveRequested += () => _dispatcher.BeginInvoke(() => SetEnabled(!Settings.IsEnabled, showToast: true));
        _tray.PresetSelected += preset => _dispatcher.BeginInvoke(() => ApplyPreset(preset, showToast: true));
        _tray.ResetRequested += () => _dispatcher.BeginInvoke(() => ResetToDefault(showToast: true));
        _tray.ToggleStartupRequested += () => _dispatcher.BeginInvoke(() =>
        {
            Settings.StartWithWindows = !Settings.StartWithWindows;
            ApplySystemSettings();
            _window?.SyncFromController();
        });
        _tray.ExitRequested += () => _dispatcher.BeginInvoke(ExitApplication);

        _hotkeys.ToggleRequested += () => _dispatcher.BeginInvoke(() => SetEnabled(!Settings.IsEnabled, showToast: true));
        _hotkeys.ResetRequested += () => _dispatcher.BeginInvoke(() => ResetToDefault(showToast: true));
        _hotkeys.CyclePresetRequested += () => _dispatcher.BeginInvoke(CycleNextPreset);
        _hotkeys.VibranceStepRequested += delta => _dispatcher.BeginInvoke(() => StepVibrance(delta));

        Engine.Apply(Settings.Profile, Settings.IsEnabled, Settings.TargetDisplayDevice);
        ApplySystemSettings(saveNow: false);
        RefreshTrayState();

        if (!startMinimizedArg)
        {
            ShowOrActivateWindow();
        }
        else
        {
            _ = Task.Delay(800).ContinueWith(_ => DwmAndWindowApi.TrimWorkingSet());
        }

        return true;
    }

    public List<NamedPreset> GetAllPresets()
    {
        var list = PresetLibrary.GetBuiltInPresets();
        list.AddRange(Settings.CustomPresets);
        return list;
    }

    public NamedPreset? FindPresetByName(string name)
    {
        return GetAllPresets().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    public void SetLanguage(string languageSetting)
    {
        Settings.Language = languageSetting;
        Loc.SetLanguage(languageSetting);
        SettingsStore.Save(Settings);
        RefreshTrayState();
        _window?.ApplyLocalization();
        _window?.SyncFromController();
    }

    public int ScanAndMergeInstalledGames()
    {
        var scanned = GameScannerService.ScanInstalledGames();
        return MergeScannedGames(scanned);
    }

    private int MergeScannedGames(List<GameProfileRule> scanned)
    {
        int added = 0;
        var existingKeys = new HashSet<string>(
            Settings.GameRules.Select(r => r.NormalizedProcessName),
            StringComparer.OrdinalIgnoreCase);

        foreach (var g in scanned)
        {
            if (existingKeys.Add(g.NormalizedProcessName))
            {
                Settings.GameRules.Insert(0, g);
                added++;
            }
        }

        SettingsStore.Save(Settings);
        RefreshTrayState();
        return scanned.Count;
    }

    public void BeginEditGameCustomProfile(GameProfileRule rule)
    {
        if (_editingGameRule is null)
        {
            _desktopSnapshotBeforeEdit = Settings.Profile.Clone();
            _desktopPresetBeforeEdit = Settings.ActivePresetName;
        }

        _editingGameRule = rule;

        // Start from existing custom profile, or clone its currently assigned preset
        var startingProfile = rule.CustomProfile?.Clone()
            ?? FindPresetByName(rule.PresetName)?.Profile.Clone()
            ?? new ColorProfile { DigitalVibrance = 200, Gamma = 1.10, ShadowBoost = 16 };

        Settings.Profile = startingProfile;
        Settings.IsEnabled = true;
        Engine.Apply(Settings.Profile, true, Settings.TargetDisplayDevice);
        _window?.SyncFromController();
    }

    public void CommitEditGameCustomProfile()
    {
        if (_editingGameRule is null) return;

        _editingGameRule.CustomProfile = Settings.Profile.Clone();
        _editingGameRule.UseCustomProfile = true;
        _editingGameRule.Enabled = true;
        _editingGameRule = null;

        if (_desktopSnapshotBeforeEdit is not null)
        {
            Settings.Profile = _desktopSnapshotBeforeEdit;
            Settings.ActivePresetName = _desktopPresetBeforeEdit ?? Settings.DesktopPresetName;
            _desktopSnapshotBeforeEdit = null;
            _desktopPresetBeforeEdit = null;
        }

        Engine.Apply(Settings.Profile, Settings.IsEnabled, Settings.TargetDisplayDevice);
        SettingsStore.Save(Settings);
        RefreshTrayState();
        _window?.SyncFromController();
    }

    public void CancelEditGameCustomProfile()
    {
        if (_editingGameRule is null) return;
        _editingGameRule = null;

        if (_desktopSnapshotBeforeEdit is not null)
        {
            Settings.Profile = _desktopSnapshotBeforeEdit;
            Settings.ActivePresetName = _desktopPresetBeforeEdit ?? Settings.DesktopPresetName;
            _desktopSnapshotBeforeEdit = null;
            _desktopPresetBeforeEdit = null;
        }

        Engine.Apply(Settings.Profile, Settings.IsEnabled, Settings.TargetDisplayDevice);
        RefreshTrayState();
        _window?.SyncFromController();
    }

    public void ApplyAndScheduleSave()
    {
        Engine.Apply(Settings.Profile, Settings.IsEnabled, Settings.TargetDisplayDevice);
        RefreshTrayState();
        if (_editingGameRule is null)
        {
            _saveDebounceTimer.Stop();
            _saveDebounceTimer.Start();
        }
    }

    public void SetEnabled(bool enabled, bool showToast = false)
    {
        Settings.IsEnabled = enabled;
        Engine.Apply(Settings.Profile, Settings.IsEnabled, Settings.TargetDisplayDevice);
        RefreshTrayState();
        SettingsStore.Save(Settings);
        _window?.SyncFromController();

        if (showToast)
            ShowOsd(
                enabled ? $"OnyxColor • {Loc.T("active")}" : $"OnyxColor • {Loc.T("bypass")}",
                enabled ? Settings.ActivePresetName : Loc.T("showing_original"),
                enabled);
    }

    public void SetComparingOriginal(bool comparing)
    {
        Engine.Apply(Settings.Profile, Settings.IsEnabled, Settings.TargetDisplayDevice, comparingOriginal: comparing);
    }

    public void ApplyPreset(NamedPreset preset, bool showToast = false)
    {
        Settings.Profile = preset.Profile.Clone();
        if (_editingGameRule is null)
            Settings.ActivePresetName = preset.Name;
        Settings.IsEnabled = true;
        Engine.Apply(Settings.Profile, Settings.IsEnabled, Settings.TargetDisplayDevice);
        RefreshTrayState();
        if (_editingGameRule is null)
            SettingsStore.Save(Settings);
        _window?.SyncFromController();

        if (showToast)
            ShowOsd(preset.Name, $"Vibrance {preset.Profile.DigitalVibrance:0}% • γ {preset.Profile.Gamma:0.00}", true);
    }

    public void CycleNextPreset()
    {
        var all = GetAllPresets();
        if (all.Count == 0) return;

        int idx = all.FindIndex(p => string.Equals(p.Name, Settings.ActivePresetName, StringComparison.OrdinalIgnoreCase));
        var next = all[(idx + 1) % all.Count];
        ApplyPreset(next, showToast: true);
    }

    public void StepVibrance(double delta)
    {
        Settings.IsEnabled = true;
        Settings.Profile.DigitalVibrance = Math.Clamp(Settings.Profile.DigitalVibrance + delta, 0, 300);
        if (_editingGameRule is null)
            Settings.ActivePresetName = Loc.T("custom");
        Engine.Apply(Settings.Profile, Settings.IsEnabled, Settings.TargetDisplayDevice);
        RefreshTrayState();
        if (_editingGameRule is null)
        {
            _saveDebounceTimer.Stop();
            _saveDebounceTimer.Start();
        }
        _window?.SyncFromController();

        ShowOsd("Digital Vibrance", $"{Settings.Profile.DigitalVibrance:0}%", true);
    }

    public void ResetToDefault(bool showToast = false)
    {
        _activeAutoGameName = null;
        Settings.Profile.ResetToDefault();
        if (_editingGameRule is null)
            Settings.ActivePresetName = "Default";
        Engine.Apply(Settings.Profile, Settings.IsEnabled, Settings.TargetDisplayDevice);
        RefreshTrayState();
        if (_editingGameRule is null)
            SettingsStore.Save(Settings);
        _window?.SyncFromController();

        if (showToast)
            ShowOsd(Loc.T("tray_reset"), "100% • γ 1.00", true);
    }

    public void SaveCustomPreset(string name, string subtitle = "Custom")
    {
        var existing = Settings.CustomPresets.FirstOrDefault(
            p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            existing.Profile = Settings.Profile.Clone();
        }
        else
        {
            Settings.CustomPresets.Add(new NamedPreset
            {
                Name = name,
                Subtitle = subtitle,
                Category = "Custom",
                IsBuiltIn = false,
                Profile = Settings.Profile.Clone()
            });
        }

        Settings.ActivePresetName = name;
        RefreshTrayState();
        SettingsStore.Save(Settings);
    }

    public void DeleteCustomPreset(string name)
    {
        Settings.CustomPresets.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (string.Equals(Settings.ActivePresetName, name, StringComparison.OrdinalIgnoreCase))
            Settings.ActivePresetName = Loc.T("custom");
        RefreshTrayState();
        SettingsStore.Save(Settings);
    }

    public bool ImportPresetFromFile(string filePath, out string importedName)
    {
        importedName = string.Empty;
        var preset = SettingsStore.ImportPreset(filePath);
        if (preset is null) return false;

        var existing = Settings.CustomPresets.FirstOrDefault(
            p => string.Equals(p.Name, preset.Name, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            existing.Profile = preset.Profile.Clone();
            existing.Subtitle = preset.Subtitle;
        }
        else
        {
            Settings.CustomPresets.Add(preset);
        }

        importedName = preset.Name;
        ApplyPreset(preset, showToast: true);
        return true;
    }

    public void AddOrUpdateGameRule(string gameName, string processName, string presetName)
    {
        string normalized = processName.Trim().EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? processName.Trim()
            : processName.Trim() + ".exe";

        var existing = Settings.GameRules.FirstOrDefault(
            r => string.Equals(r.NormalizedProcessName, normalized[..^4], StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            existing.GameName = string.IsNullOrWhiteSpace(gameName) ? existing.GameName : gameName.Trim();
            existing.PresetName = presetName;
            existing.UseCustomProfile = false;
            existing.Enabled = true;
        }
        else
        {
            Settings.GameRules.Insert(0, new GameProfileRule
            {
                GameName = string.IsNullOrWhiteSpace(gameName) ? normalized[..^4] : gameName.Trim(),
                ProcessName = normalized,
                Source = "PC",
                PresetName = presetName,
                Enabled = true
            });
        }

        SettingsStore.Save(Settings);
    }

    public void RemoveGameRule(GameProfileRule rule)
    {
        if (ReferenceEquals(_editingGameRule, rule))
            CancelEditGameCustomProfile();
        Settings.GameRules.Remove(rule);
        SettingsStore.Save(Settings);
    }

    public void ApplySystemSettings(bool saveNow = true)
    {
        StartupService.SetEnabled(Settings.StartWithWindows, Settings.StartMinimized);

        if (Settings.GlobalHotkeysEnabled) _hotkeys.Enable();
        else _hotkeys.Disable();

        if (Settings.LutGuardEnabled) _lutGuardTimer.Start();
        else _lutGuardTimer.Stop();

        if (Settings.GameAutoSwitchEnabled) _gameDetector.Start();
        else
        {
            _gameDetector.Stop();
            _activeAutoGameName = null;
        }

        RefreshTrayState();
        if (saveNow) SettingsStore.Save(Settings);
    }

    private void HandleForegroundProcess(string procName)
    {
        if (!Settings.GameAutoSwitchEnabled || IsExiting || _editingGameRule is not null) return;

        if (string.Equals(procName, "onyxcolor", StringComparison.OrdinalIgnoreCase))
            return;

        var matchedRule = Settings.GameRules.FirstOrDefault(r =>
            r.Enabled && string.Equals(r.NormalizedProcessName, procName, StringComparison.OrdinalIgnoreCase));

        if (matchedRule is not null)
        {
            ColorProfile? targetProfile = matchedRule.UseCustomProfile && matchedRule.CustomProfile is not null
                ? matchedRule.CustomProfile
                : FindPresetByName(matchedRule.PresetName)?.Profile;

            if (targetProfile is null) return;

            string profileDisplayName = matchedRule.UseCustomProfile && matchedRule.CustomProfile is not null
                ? Loc.T("custom_profile_tag")
                : matchedRule.PresetName;

            if (_activeAutoGameName is null)
            {
                _savedDesktopProfileBeforeGame = Settings.Profile.Clone();
                _savedDesktopPresetNameBeforeGame = Settings.ActivePresetName;
            }

            if (!string.Equals(_activeAutoGameName, matchedRule.GameName, StringComparison.OrdinalIgnoreCase))
            {
                _activeAutoGameName = matchedRule.GameName;
                Settings.Profile = targetProfile.Clone();
                Settings.ActivePresetName = profileDisplayName;
                Settings.IsEnabled = true;
                Engine.Apply(Settings.Profile, true, Settings.TargetDisplayDevice);
                RefreshTrayState();
                _window?.SyncFromController();

                ShowOsd(matchedRule.GameName, $"{profileDisplayName} • {targetProfile.DigitalVibrance:0}%", true);
            }
        }
        else if (_activeAutoGameName is not null)
        {
            _activeAutoGameName = null;
            var fallbackPreset = FindPresetByName(Settings.DesktopPresetName);
            if (_savedDesktopProfileBeforeGame is not null)
            {
                Settings.Profile = _savedDesktopProfileBeforeGame.Clone();
                Settings.ActivePresetName = _savedDesktopPresetNameBeforeGame ?? Settings.DesktopPresetName;
                _savedDesktopProfileBeforeGame = null;
            }
            else if (fallbackPreset is not null)
            {
                Settings.Profile = fallbackPreset.Profile.Clone();
                Settings.ActivePresetName = fallbackPreset.Name;
            }

            Engine.Apply(Settings.Profile, Settings.IsEnabled, Settings.TargetDisplayDevice);
            RefreshTrayState();
            _window?.SyncFromController();

            ShowOsd(Loc.T("desktop_fallback"), Settings.ActivePresetName, Settings.IsEnabled);
        }
    }

    private void ShowOsd(string title, string detail, bool isActive)
    {
        if (!Settings.ShowGameOsdToast) return;
        try
        {
            _osdToast ??= new OsdToastWindow();
            _osdToast.ShowToast(title, detail, isActive);
        }
        catch { }
    }

    public void ToggleWindowVisibility()
    {
        if (_window is not null && _window.IsVisible)
            HideToTray();
        else
            ShowOrActivateWindow();
    }

    public void ShowOrActivateWindow()
    {
        _window ??= new MainWindow(this);
        _window.ApplyLocalization();
        _window.SyncFromController();
        if (!_window.IsVisible)
            _window.Show();
        if (_window.WindowState == WindowState.Minimized)
            _window.WindowState = WindowState.Normal;
        _window.Activate();
        _window.Focus();
    }

    public void HideToTray()
    {
        if (_editingGameRule is not null)
            CancelEditGameCustomProfile();

        if (_window is not null)
        {
            _window.Hide();
            var old = _window;
            _window = null;
            old.ForceCloseForTray();
        }

        _ = Task.Delay(350).ContinueWith(_ => DwmAndWindowApi.TrimWorkingSet());
    }

    public void ExitApplication()
    {
        if (IsExiting) return;
        IsExiting = true;
        if (_editingGameRule is not null)
            CancelEditGameCustomProfile();
        SettingsStore.Save(Settings);
        Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    private void RefreshTrayState()
    {
        string label = _activeAutoGameName is not null
            ? $"{_activeAutoGameName} ({Settings.ActivePresetName})"
            : Settings.ActivePresetName;
        var gpu = Engine.PrimaryGpu;
        string gpuShort = $"{gpu.Vendor} • {gpu.Name}";
        _tray?.UpdateState(Settings.IsEnabled, Settings.StartWithWindows, label, gpuShort, GetAllPresets());
    }

    public void Dispose()
    {
        _saveDebounceTimer.Stop();
        _lutGuardTimer.Stop();
        _gameDetector.Dispose();
        _hotkeys.Dispose();
        _osdToast?.Close();
        _tray?.Dispose();
        Engine.Dispose(restoreDefaults: Settings.RestoreColorsOnExit);
        _singleInstance.Dispose();
    }
}
