using System.IO;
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
/// Installed Game Scanner, Custom Tray Menu, Customizable Hotkeys, OSD Toast, Localization, and MainWindow.
/// </summary>
public sealed class AppController : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _saveDebounceTimer;
    private readonly DispatcherTimer _lutGuardTimer;
    private readonly SingleInstanceService _singleInstance = new();
    private readonly HotkeyService _hotkeys = new();
    private readonly GameDetectorService _gameDetector = new();
    private readonly AdaptiveDarkBoostService _adaptiveDark = new();
    private TrayService? _tray;
    private MainWindow? _window;
    private OsdToastWindow? _osdToast;

    private string? _activeAutoGameName;
    private ColorProfile? _savedDesktopProfileBeforeGame;
    private string? _savedDesktopPresetNameBeforeGame;

    private GameProfileRule? _editingGameRule;
    private ColorProfile? _desktopSnapshotBeforeEdit;
    private string? _desktopPresetBeforeEdit;
    private UpdateCheckResult? _availableUpdate;
    private bool _isUpdating;

    public AppSettings Settings { get; }
    public ColorEngine Engine { get; }
    public bool IsExiting { get; private set; }
    public string? ActiveAutoGameName => _activeAutoGameName;
    public GameProfileRule? EditingGameRule => _editingGameRule;
    public UpdateCheckResult? AvailableUpdate => _availableUpdate;
    public bool IsUpdating => _isUpdating;
    public double LiveAdaptiveBoost => _adaptiveDark.CurrentBoostPercent;
    public double LiveSceneDarkness => _adaptiveDark.CurrentSceneDarkness;

    public bool ShouldEffectBeActiveNow =>
        _editingGameRule is not null ||
        (Settings.IsEnabled && (!Settings.OnlyActiveInGames || _activeAutoGameName is not null));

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

        _lutGuardTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _lutGuardTimer.Tick += (_, _) =>
        {
            if (ShouldEffectBeActiveNow)
                Engine.ReapplyCurrent();
        };

        Engine.DisplaysChanged += () => _window?.OnDisplaysChanged();
        _gameDetector.ForegroundProcessChanged += proc => _dispatcher.BeginInvoke(() => HandleForegroundProcess(proc));
        _adaptiveDark.AdaptiveBoostChanged += (boost, darkness) =>
        {
            if (!_dispatcher.HasShutdownStarted && !IsExiting)
            {
                _dispatcher.BeginInvoke(() =>
                {
                    Engine.UpdateAdaptiveLut(boost);
                    _window?.OnAdaptiveDarkTelemetry(boost, darkness);
                });
            }
        };
    }

    public bool TryStart(bool startMinimizedArg)
    {
        if (!_singleInstance.Acquire(() => _dispatcher.BeginInvoke(ShowOrActivateWindow)))
            return false;

        _tray = new TrayService();
        _tray.OpenWindowRequested += () => _dispatcher.BeginInvoke(ToggleWindowVisibility);
        _tray.ToggleActiveRequested += () => _dispatcher.BeginInvoke(() => SetEnabled(!Settings.IsEnabled, showToast: true));
        _tray.ToggleGameDetectRequested += () => _dispatcher.BeginInvoke(() =>
        {
            Settings.GameAutoSwitchEnabled = !Settings.GameAutoSwitchEnabled;
            ApplySystemSettings();
            _window?.SyncFromController();
        });
        _tray.ToggleGameRuleRequested += rule => _dispatcher.BeginInvoke(() =>
        {
            rule.Enabled = !rule.Enabled;
            SettingsStore.Save(Settings);
            RefreshTrayState();
            _window?.RebuildGamesPanel();
        });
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
        _hotkeys.PresetHotkeyTriggered += name => _dispatcher.BeginInvoke(() =>
        {
            var preset = FindPresetByName(name);
            if (preset is not null)
                ApplyPreset(preset, showToast: true);
        });

        Engine.Apply(Settings.Profile, ShouldEffectBeActiveNow, Settings.TargetDisplayDevice);
        ApplySystemSettings(saveNow: false);
        RefreshTrayState();

        if (!startMinimizedArg)
            ShowOrActivateWindow();
        else
            _ = Task.Delay(800).ContinueWith(_ => DwmAndWindowApi.TrimWorkingSet());

        // Check GitHub Releases once shortly after startup (non-blocking, 0% idle CPU)
        if (Settings.AutoCheckUpdates)
        {
            _ = Task.Delay(3200).ContinueWith(_ => _dispatcher.BeginInvoke(async () =>
            {
                if (!IsExiting)
                    await CheckForUpdatesAsync(allowAutoInstall: Settings.AutoInstallUpdates, userInitiated: false);
            }));
        }

        return true;
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(bool allowAutoInstall = false, bool userInitiated = true)
    {
        var result = await UpdateService.CheckForUpdateAsync();
        if (result.UpdateAvailable)
        {
            _availableUpdate = result;
            _window?.OnUpdateStateChanged(result, null);

            if (allowAutoInstall && !_isUpdating)
            {
                ShowOsd($"OnyxColor {result.LatestTag}", Loc.T("upd_downloading"), true);
                await DownloadAndApplyUpdateAsync(result);
            }
            else if (!userInitiated)
            {
                ShowOsd($"OnyxColor {result.LatestTag}", Loc.T("upd_available"), true);
            }
        }
        else if (userInitiated)
        {
            _window?.OnUpdateStateChanged(result, null);
        }

        return result;
    }

    public async Task<bool> DownloadAndApplyUpdateAsync(UpdateCheckResult? update = null)
    {
        var target = update ?? _availableUpdate;
        if (target is null || !target.UpdateAvailable || _isUpdating) return false;

        _isUpdating = true;
        _window?.OnUpdateStateChanged(target, 0);

        string? staged = await UpdateService.DownloadUpdateAsync(
            target.DownloadUrl,
            pct => _dispatcher.BeginInvoke(() => _window?.OnUpdateStateChanged(target, pct)));

        if (string.IsNullOrEmpty(staged))
        {
            _isUpdating = false;
            _window?.OnUpdateStateChanged(target, -1);
            return false;
        }

        bool relaunchMinimized = _window is null || !_window.IsVisible;
        if (UpdateService.LaunchAtomicSwapAndRestart(staged, relaunchMinimized))
        {
            ShowOsd($"OnyxColor {target.LatestTag}", Loc.T("upd_restarting"), true);
            ExitApplication();
            return true;
        }

        _isUpdating = false;
        _window?.OnUpdateStateChanged(target, -1);
        return false;
    }

    public List<NamedPreset> GetAllPresets()
    {
        var list = PresetLibrary.GetBuiltInPresets();
        list.AddRange(Settings.CustomPresets);
        return list;
    }

    public NamedPreset? FindPresetByName(string name) =>
        GetAllPresets().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    public void SetLanguage(string languageSetting)
    {
        Settings.Language = languageSetting;
        Loc.SetLanguage(languageSetting);
        SettingsStore.Save(Settings);
        RefreshTrayState();
        _window?.ApplyLocalization();
        _window?.SyncFromController();
        _window?.RebuildGamesPanel();
        _window?.RebuildHotkeysPanel();
    }

    public int ScanAndMergeInstalledGames()
    {
        var scanned = GameScannerService.ScanInstalledGames();
        return MergeScannedGames(scanned);
    }

    private int MergeScannedGames(List<GameProfileRule> scanned)
    {
        var existingByKey = Settings.GameRules.ToDictionary(r => r.NormalizedProcessName, StringComparer.OrdinalIgnoreCase);

        foreach (var g in scanned)
        {
            if (existingByKey.TryGetValue(g.NormalizedProcessName, out var existing))
            {
                if (string.IsNullOrWhiteSpace(existing.ExecutablePath) && !string.IsNullOrWhiteSpace(g.ExecutablePath))
                    existing.ExecutablePath = g.ExecutablePath;
                if (string.IsNullOrWhiteSpace(existing.IconPath) && !string.IsNullOrWhiteSpace(g.IconPath))
                    existing.IconPath = g.IconPath;
            }
            else
            {
                Settings.GameRules.Add(g);
                existingByKey[g.NormalizedProcessName] = g;
            }
        }

        Settings.GameRules = Settings.GameRules
            .OrderByDescending(g => g.CustomProfile is not null)
            .ThenBy(g => g.GameName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        Settings.HasPerformedInitialGameScan = true;
        SettingsStore.Save(Settings);
        RefreshTrayState();
        return scanned.Count;
    }

    public GameProfileRule AddGameFromExePath(string fullExePath, string? displayName = null)
    {
        string fileName = Path.GetFileName(fullExePath);
        string name = string.IsNullOrWhiteSpace(displayName)
            ? Path.GetFileNameWithoutExtension(fileName)
            : displayName.Trim();

        string key = Path.GetFileNameWithoutExtension(fileName).ToLowerInvariant();
        var existing = Settings.GameRules.FirstOrDefault(r => r.NormalizedProcessName == key);
        if (existing is not null)
        {
            if (File.Exists(fullExePath)) existing.ExecutablePath = fullExePath;
            return existing;
        }

        var rule = new GameProfileRule
        {
            GameName = name,
            ProcessName = fileName,
            ExecutablePath = File.Exists(fullExePath) ? fullExePath : string.Empty,
            Source = "PC",
            Enabled = false
        };
        Settings.GameRules.Insert(0, rule);
        SettingsStore.Save(Settings);
        RefreshTrayState();
        return rule;
    }

    public void RemoveGameRule(GameProfileRule rule)
    {
        if (ReferenceEquals(_editingGameRule, rule))
            CancelEditGameCustomProfile();
        Settings.GameRules.Remove(rule);
        SettingsStore.Save(Settings);
        RefreshTrayState();
    }

    public void BeginEditGameCustomProfile(GameProfileRule rule)
    {
        if (_editingGameRule is null)
        {
            _desktopSnapshotBeforeEdit = Settings.Profile.Clone();
            _desktopPresetBeforeEdit = Settings.ActivePresetName;
        }

        _editingGameRule = rule;
        Settings.Profile = rule.CustomProfile?.Clone() ?? new ColorProfile();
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

        Settings.GameRules = Settings.GameRules
            .OrderByDescending(g => g.CustomProfile is not null)
            .ThenBy(g => g.GameName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        Engine.Apply(Settings.Profile, ShouldEffectBeActiveNow, Settings.TargetDisplayDevice);
        SettingsStore.Save(Settings);
        RefreshTrayState();
        _window?.SyncFromController();
        _window?.RebuildGamesPanel();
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

        Engine.Apply(Settings.Profile, ShouldEffectBeActiveNow, Settings.TargetDisplayDevice);
        RefreshTrayState();
        _window?.SyncFromController();
    }

    private void SyncAdaptiveDarkEngine()
    {
        bool runAdaptive = ShouldEffectBeActiveNow && Settings.Profile.AdaptiveDarkBoost;
        _adaptiveDark.Configure(runAdaptive, Settings.Profile.AdaptiveDarkMax);
    }

    public void ApplyAndScheduleSave()
    {
        SyncAdaptiveDarkEngine();
        Engine.Apply(Settings.Profile, ShouldEffectBeActiveNow, Settings.TargetDisplayDevice, adaptiveExtraBoost: LiveAdaptiveBoost);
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
        SyncAdaptiveDarkEngine();
        Engine.Apply(Settings.Profile, ShouldEffectBeActiveNow, Settings.TargetDisplayDevice, adaptiveExtraBoost: LiveAdaptiveBoost);
        RefreshTrayState();
        SettingsStore.Save(Settings);
        _window?.SyncFromController();

        if (showToast)
            ShowOsd(
                enabled ? $"OnyxColor · {Loc.T("active")}" : $"OnyxColor · {Loc.T("bypass")}",
                enabled ? Settings.ActivePresetName : Loc.T("showing_original"),
                enabled);
    }

    public void SetComparingOriginal(bool comparing) =>
        Engine.Apply(Settings.Profile, ShouldEffectBeActiveNow, Settings.TargetDisplayDevice, comparingOriginal: comparing, adaptiveExtraBoost: LiveAdaptiveBoost);

    public void ApplyPreset(NamedPreset preset, bool showToast = false)
    {
        Settings.Profile = preset.Profile.Clone();
        if (_editingGameRule is null)
            Settings.ActivePresetName = preset.Name;
        Settings.IsEnabled = true;
        SyncAdaptiveDarkEngine();
        Engine.Apply(Settings.Profile, ShouldEffectBeActiveNow, Settings.TargetDisplayDevice, adaptiveExtraBoost: LiveAdaptiveBoost);
        RefreshTrayState();
        if (_editingGameRule is null)
            SettingsStore.Save(Settings);
        _window?.SyncFromController();

        if (showToast)
            ShowOsd(preset.Name, $"Vibrance {preset.Profile.DigitalVibrance:0}% · Dark {preset.Profile.DarkAreaBoost:0}%", true);
    }

    public void CycleNextPreset()
    {
        // Cycle through user's own saved profiles (+ Default) when custom profiles exist
        var pool = Settings.CustomPresets.Count > 0
            ? new List<NamedPreset> { PresetLibrary.GetBuiltInPresets()[0] }.Concat(Settings.CustomPresets).ToList()
            : GetAllPresets();

        if (pool.Count == 0) return;

        int idx = pool.FindIndex(p => string.Equals(p.Name, Settings.ActivePresetName, StringComparison.OrdinalIgnoreCase));
        var next = pool[(idx + 1) % pool.Count];
        ApplyPreset(next, showToast: true);
    }

    public void StepVibrance(double delta)
    {
        Settings.IsEnabled = true;
        Settings.Profile.DigitalVibrance = Math.Clamp(Settings.Profile.DigitalVibrance + delta, 0, 300);
        if (_editingGameRule is null)
            Settings.ActivePresetName = Loc.T("custom");
        Engine.Apply(Settings.Profile, ShouldEffectBeActiveNow, Settings.TargetDisplayDevice);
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
        Engine.Apply(Settings.Profile, ShouldEffectBeActiveNow, Settings.TargetDisplayDevice);
        RefreshTrayState();
        if (_editingGameRule is null)
            SettingsStore.Save(Settings);
        _window?.SyncFromController();

        if (showToast)
            ShowOsd(Loc.T("tray_reset"), "100% · γ 1.00", true);
    }

    public void SaveCustomPreset(string name, string subtitle = "Custom")
    {
        var existing = Settings.CustomPresets.FirstOrDefault(
            p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
            existing.Profile = Settings.Profile.Clone();
        else
            Settings.CustomPresets.Add(new NamedPreset
            {
                Name = name,
                Subtitle = subtitle,
                Category = "Custom",
                IsBuiltIn = false,
                Profile = Settings.Profile.Clone()
            });

        Settings.ActivePresetName = name;
        RefreshTrayState();
        SettingsStore.Save(Settings);
        _window?.RebuildHotkeysPanel();
    }

    public void DeleteCustomPreset(string name)
    {
        Settings.CustomPresets.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        Settings.PresetHotkeys.Remove(name);
        if (string.Equals(Settings.ActivePresetName, name, StringComparison.OrdinalIgnoreCase))
            Settings.ActivePresetName = Loc.T("custom");
        ApplyHotkeys();
        RefreshTrayState();
        SettingsStore.Save(Settings);
        _window?.RebuildHotkeysPanel();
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
        _window?.RebuildHotkeysPanel();
        return true;
    }

    public void ApplyHotkeys()
    {
        _hotkeys.ApplyBindings(Settings);
        SettingsStore.Save(Settings);
    }

    public void ApplySystemSettings(bool saveNow = true)
    {
        StartupService.SetEnabled(Settings.StartWithWindows, Settings.StartMinimized);
        _hotkeys.ApplyBindings(Settings);

        if (Settings.LutGuardEnabled) _lutGuardTimer.Start();
        else _lutGuardTimer.Stop();

        if (Settings.GameAutoSwitchEnabled || Settings.OnlyActiveInGames)
            _gameDetector.Start();
        else
        {
            _gameDetector.Stop();
            _activeAutoGameName = null;
        }

        SyncAdaptiveDarkEngine();
        Engine.Apply(Settings.Profile, ShouldEffectBeActiveNow, Settings.TargetDisplayDevice, adaptiveExtraBoost: LiveAdaptiveBoost);
        RefreshTrayState();
        if (saveNow) SettingsStore.Save(Settings);
    }

    private void HandleForegroundProcess(string procName)
    {
        if ((!Settings.GameAutoSwitchEnabled && !Settings.OnlyActiveInGames) || IsExiting || _editingGameRule is not null)
            return;

        if (string.Equals(procName, "onyxcolor", StringComparison.OrdinalIgnoreCase))
            return;

        var matchedRule = Settings.GameRules.FirstOrDefault(r =>
            r.Enabled &&
            r.CustomProfile is not null &&
            string.Equals(r.NormalizedProcessName, procName, StringComparison.OrdinalIgnoreCase));

        if (matchedRule is not null && matchedRule.CustomProfile is not null)
        {
            if (_activeAutoGameName is null)
            {
                _savedDesktopProfileBeforeGame = Settings.Profile.Clone();
                _savedDesktopPresetNameBeforeGame = Settings.ActivePresetName;
            }

            if (!string.Equals(_activeAutoGameName, matchedRule.GameName, StringComparison.OrdinalIgnoreCase))
            {
                _activeAutoGameName = matchedRule.GameName;
                Settings.Profile = matchedRule.CustomProfile.Clone();
                Settings.ActivePresetName = matchedRule.GameName;
                Engine.Apply(Settings.Profile, ShouldEffectBeActiveNow, Settings.TargetDisplayDevice);
                RefreshTrayState();
                _window?.SyncFromController();

                ShowOsd(matchedRule.GameName, $"Vibrance {matchedRule.CustomProfile.DigitalVibrance:0}% · Dark {matchedRule.CustomProfile.DarkAreaBoost:0}%", true);
            }
        }
        else if (_activeAutoGameName is not null)
        {
            _activeAutoGameName = null;
            if (_savedDesktopProfileBeforeGame is not null)
            {
                Settings.Profile = _savedDesktopProfileBeforeGame.Clone();
                Settings.ActivePresetName = _savedDesktopPresetNameBeforeGame ?? Settings.DesktopPresetName;
                _savedDesktopProfileBeforeGame = null;
            }

            Engine.Apply(Settings.Profile, ShouldEffectBeActiveNow, Settings.TargetDisplayDevice);
            RefreshTrayState();
            _window?.SyncFromController();

            ShowOsd("OnyxColor", Settings.OnlyActiveInGames ? Loc.T("showing_original") : Settings.ActivePresetName, ShouldEffectBeActiveNow);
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
        _window.RebuildGamesPanel();
        _window.RebuildHotkeysPanel();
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
        string label = _activeAutoGameName ?? Settings.ActivePresetName;
        var gpu = Engine.PrimaryGpu;
        string gpuShort = $"{gpu.Vendor} · {gpu.Name}";
        _tray?.UpdateState(
            ShouldEffectBeActiveNow,
            Settings.GameAutoSwitchEnabled,
            Settings.StartWithWindows,
            label,
            gpuShort,
            GetAllPresets(),
            Settings.GameRules);
    }

    public void Dispose()
    {
        _saveDebounceTimer.Stop();
        _lutGuardTimer.Stop();
        _adaptiveDark.Dispose();
        _gameDetector.Dispose();
        _hotkeys.Dispose();
        _osdToast?.Close();
        _tray?.Dispose();
        Engine.Dispose(restoreDefaults: Settings.RestoreColorsOnExit);
        _singleInstance.Dispose();
    }
}
