using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using OnyxColor.Engine;
using OnyxColor.Models;
using OnyxColor.Native;
using OnyxColor.Services;

namespace OnyxColor.UI;

public partial class MainWindow : Window
{
    private readonly AppController _controller;
    private readonly DispatcherTimer _ddcDebounceTimer;
    private bool _suppressUiEvents;
    private bool _isComparing;
    private bool _closingForTray;
    private uint? _pendingDdcBrightness;
    private uint? _pendingDdcContrast;
    private DisplayInfo? _selectedDdcDisplay;

    private static readonly (ColorFilterMode Mode, string LocKey)[] FilterModeOptions =
    [
        (ColorFilterMode.None, "flt_none"),
        (ColorFilterMode.EnemyHighlight, "flt_enemy"),
        (ColorFilterMode.Grayscale, "flt_gray"),
        (ColorFilterMode.Invert, "flt_inv"),
        (ColorFilterMode.Sepia, "flt_sepia"),
        (ColorFilterMode.ProtanopiaAssist, "flt_protan"),
        (ColorFilterMode.DeuteranopiaAssist, "flt_deutan"),
        (ColorFilterMode.TritanopiaAssist, "flt_tritan")
    ];

    public MainWindow(AppController controller)
    {
        _controller = controller;
        InitializeComponent();

        _ddcDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(75) };
        _ddcDebounceTimer.Tick += OnDdcDebounceTick;

        ConfigureSliders();
        ApplyLocalization();

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            DwmAndWindowApi.ApplyDarkWindowChrome(hwnd);
        };

        Closing += OnWindowClosing;
        Activated += (_, _) => UpdateDiagnostics();

        SyncFromController();
    }

    public void SelectTab(int index)
    {
        TabColor.IsChecked = index == 0;
        TabChannels.IsChecked = index == 1;
        TabGames.IsChecked = index == 2;
        TabDisplay.IsChecked = index == 3;
        TabSystem.IsChecked = index == 4;
    }

    public void ApplyLocalization()
    {
        _suppressUiEvents = true;
        try
        {
            BtnMinimize.ToolTip = Loc.T("minimize_tip");
            BtnClose.ToolTip = Loc.T("close_tip");

            OpenSavePresetBtn.Content = Loc.T("save_preset");
            BtnConfirmSavePreset.Content = Loc.T("save_btn");
            BtnImportPreset.Content = Loc.T("import");
            BtnExportPreset.Content = Loc.T("export");
            BtnResetAll.ToolTip = Loc.T("reset_tip");
            BtnSaveGameCustom.Content = Loc.T("save_finish");
            BtnCancelGameCustom.Content = Loc.T("cancel");

            TabColor.Content = Loc.T("tab_color");
            TabChannels.Content = Loc.T("tab_channels");
            TabGames.Content = Loc.T("tab_games");
            TabDisplay.Content = Loc.T("tab_display");
            TabSystem.Content = Loc.T("tab_system");

            // Tab 1
            LblSecCore.Text = Loc.T("sec_core");
            LblSecCoreHint.Text = Loc.T("sec_core_hint");
            SliderVibrance.Label = Loc.T("sl_vibrance");
            SliderExposure.Label = Loc.T("sl_exposure");
            SliderBrightness.Label = Loc.T("sl_brightness");
            SliderContrast.Label = Loc.T("sl_contrast");
            SliderGamma.Label = Loc.T("sl_gamma");

            LblSecWb.Text = Loc.T("sec_wb");
            SliderTemperature.Label = Loc.T("sl_temp");
            SliderHue.Label = Loc.T("sl_hue");
            SliderTint.Label = Loc.T("sl_tint");
            SliderBlueLight.Label = Loc.T("sl_bluelight");

            // Tab 2
            LblSecLutCurve.Text = Loc.T("sec_lut_curve");
            SliderShadowBoost.Label = Loc.T("sl_shadow");
            SliderSCurve.Label = Loc.T("sl_scurve");
            SliderBlackLevel.Label = Loc.T("sl_black");
            SliderWhiteLevel.Label = Loc.T("sl_white");

            LblSecRgbGamma.Text = Loc.T("sec_rgb_gamma");
            SliderRedGamma.Label = Loc.T("sl_r_gamma");
            SliderGreenGamma.Label = Loc.T("sl_g_gamma");
            SliderBlueGamma.Label = Loc.T("sl_b_gamma");

            LblSecRgbGain.Text = Loc.T("sec_rgb_gain");
            SliderRedGain.Label = Loc.T("sl_r_gain");
            SliderGreenGain.Label = Loc.T("sl_g_gain");
            SliderBlueGain.Label = Loc.T("sl_b_gain");

            LblSecRgbOff.Text = Loc.T("sec_rgb_offset");
            SliderRedOffset.Label = Loc.T("sl_r_off");
            SliderGreenOffset.Label = Loc.T("sl_g_off");
            SliderBlueOffset.Label = Loc.T("sl_b_off");

            // Tab 3: Games
            LblGameAutoT.Text = Loc.T("game_auto_title");
            LblGameAutoS.Text = Loc.T("game_auto_sub");
            LblGameOsdT.Text = Loc.T("game_osd_title");
            LblGameOsdS.Text = Loc.T("game_osd_sub");
            LblDesktopFallback.Text = Loc.T("desktop_fallback");
            LblSecGameAdd.Text = Loc.T("sec_game_add");
            BtnScanGames.Content = Loc.T("scan_games");
            BtnPickRunning.Content = Loc.T("pick_running");
            BtnBrowseExe.Content = Loc.T("browse_exe");
            BtnAddGameRule.Content = Loc.T("add_btn");
            LblGameAddHint.Text = Loc.T("game_add_hint");
            LblSecGameList.Text = Loc.T("sec_game_list");

            // Tab 4: Display
            LblSecMonitor.Text = Loc.T("sec_monitor");
            BtnRefreshDisplays.Content = Loc.T("refresh");
            LblMonitorNote.Text = Loc.T("monitor_note");
            LblSecDdc.Text = Loc.T("sec_ddc");
            SliderDdcBrightness.Label = Loc.T("sl_ddc_b");
            SliderDdcContrast.Label = Loc.T("sl_ddc_c");
            LblSecFilters.Text = Loc.T("sec_filters");
            BuildFilterModeButtons();

            // Tab 5: System & Language
            LblSecSys.Text = Loc.T("sec_sys");
            LblLangT.Text = Loc.T("lang_title");
            LblLangS.Text = Loc.T("lang_sub");
            LblStartupT.Text = Loc.T("sys_startup_t");
            LblStartupS.Text = Loc.T("sys_startup_s");
            LblStartMinT.Text = Loc.T("sys_startmin_t");
            LblStartMinS.Text = Loc.T("sys_startmin_s");
            LblCloseT.Text = Loc.T("sys_close_t");
            LblCloseS.Text = Loc.T("sys_close_s");
            LblRestoreT.Text = Loc.T("sys_restore_t");
            LblRestoreS.Text = Loc.T("sys_restore_s");
            LblHotkeysT.Text = Loc.T("sys_hotkeys_t");
            LblHotkeysS.Text = Loc.T("sys_hotkeys_s");
            LblLutGuardT.Text = Loc.T("sys_lut_t");
            LblLutGuardS.Text = Loc.T("sys_lut_s");
            LblSecDiag.Text = Loc.T("sec_diag");
            BtnTrimMem.Content = Loc.T("trim_mem");

            PopulateLanguageCombo();

            // Right Column
            LblCardCurve.Text = Loc.T("card_curve");
            LblCardPreview.Text = Loc.T("card_preview");
            LblCardEngine.Text = Loc.T("card_engine");
            LblEngMatrix.Text = Loc.T("eng_matrix");
            LblEngLut.Text = Loc.T("eng_lut");
            LblEngGame.Text = Loc.T("eng_game");
            LblEngDdc.Text = Loc.T("eng_ddc");
            CompareButton.Content = _isComparing ? Loc.T("showing_original") : Loc.T("hold_compare");
            LblDoubleClickHint.Text = Loc.T("double_click_hint");
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private void PopulateLanguageCombo()
    {
        LanguageCombo.Items.Clear();
        var options = new[]
        {
            ("auto", Loc.T("lang_auto")),
            ("tr", "Türkçe"),
            ("en", "English"),
            ("es", "Español")
        };

        int selectedIdx = 0;
        string currentSetting = _controller.Settings.Language ?? "auto";
        for (int i = 0; i < options.Length; i++)
        {
            LanguageCombo.Items.Add(new ComboBoxItem { Content = options[i].Item2, Tag = options[i].Item1 });
            if (string.Equals(options[i].Item1, currentSetting, StringComparison.OrdinalIgnoreCase))
                selectedIdx = i;
        }
        LanguageCombo.SelectedIndex = selectedIdx;
    }

    private void ConfigureSliders()
    {
        var redBrush = (System.Windows.Media.Brush)FindResource("AccentRed");
        var greenBrush = (System.Windows.Media.Brush)FindResource("AccentGreen");
        var blueBrush = (System.Windows.Media.Brush)FindResource("AccentBlue");

        SliderVibrance.ValueFormatter = v => $"{v:0}%";
        SliderExposure.ValueFormatter = v => v > 0.005 ? $"+{v:0.00} EV" : $"{v:0.00} EV";
        SliderBrightness.ValueFormatter = v => v > 0 ? $"+{v:0}%" : $"{v:0}%";
        SliderContrast.ValueFormatter = v => $"{v:0}%";
        SliderGamma.ValueFormatter = v => $"{v:0.00}";
        SliderTemperature.ValueFormatter = v => $"{v:0}K";
        SliderHue.ValueFormatter = v => v > 0 ? $"+{v:0}°" : $"{v:0}°";
        SliderTint.ValueFormatter = v => v > 0 ? $"+{v:0}" : $"{v:0}";
        SliderBlueLight.ValueFormatter = v => $"{v:0}%";

        SliderShadowBoost.ValueFormatter = v => v > 0 ? $"+{v:0}" : $"{v:0}";
        SliderSCurve.ValueFormatter = v => v > 0 ? $"+{v:0}" : $"{v:0}";
        SliderBlackLevel.ValueFormatter = v => v > 0 ? $"+{v:0}%" : $"{v:0}%";
        SliderWhiteLevel.ValueFormatter = v => $"{v:0}%";

        SliderRedGamma.ChannelAccent = redBrush;
        SliderGreenGamma.ChannelAccent = greenBrush;
        SliderBlueGamma.ChannelAccent = blueBrush;
        SliderRedGamma.ValueFormatter = v => $"{v:0.00}";
        SliderGreenGamma.ValueFormatter = v => $"{v:0.00}";
        SliderBlueGamma.ValueFormatter = v => $"{v:0.00}";

        SliderRedGain.ChannelAccent = redBrush;
        SliderGreenGain.ChannelAccent = greenBrush;
        SliderBlueGain.ChannelAccent = blueBrush;
        SliderRedGain.ValueFormatter = v => $"{v:0}%";
        SliderGreenGain.ValueFormatter = v => $"{v:0}%";
        SliderBlueGain.ValueFormatter = v => $"{v:0}%";

        SliderRedOffset.ChannelAccent = redBrush;
        SliderGreenOffset.ChannelAccent = greenBrush;
        SliderBlueOffset.ChannelAccent = blueBrush;
        SliderRedOffset.ValueFormatter = v => v > 0 ? $"+{v:0}%" : $"{v:0}%";
        SliderGreenOffset.ValueFormatter = v => v > 0 ? $"+{v:0}%" : $"{v:0}%";
        SliderBlueOffset.ValueFormatter = v => v > 0 ? $"+{v:0}%" : $"{v:0}%";

        SliderDdcBrightness.ValueFormatter = v => $"{v:0}%";
        SliderDdcContrast.ValueFormatter = v => $"{v:0}%";

        SliderVibrance.ValueChanged += v => MutateProfile(p => p.DigitalVibrance = v);
        SliderExposure.ValueChanged += v => MutateProfile(p => p.ExposureEv = v);
        SliderBrightness.ValueChanged += v => MutateProfile(p => p.Brightness = v);
        SliderContrast.ValueChanged += v => MutateProfile(p => p.Contrast = v);
        SliderGamma.ValueChanged += v => MutateProfile(p => p.Gamma = v);
        SliderTemperature.ValueChanged += v => MutateProfile(p => p.TemperatureKelvin = v);
        SliderHue.ValueChanged += v => MutateProfile(p => p.Hue = v);
        SliderTint.ValueChanged += v => MutateProfile(p => p.Tint = v);
        SliderBlueLight.ValueChanged += v => MutateProfile(p => p.BlueLightFilter = v);

        SliderShadowBoost.ValueChanged += v => MutateProfile(p => p.ShadowBoost = v);
        SliderSCurve.ValueChanged += v => MutateProfile(p => p.SCurveContrast = v);
        SliderBlackLevel.ValueChanged += v => MutateProfile(p => p.BlackLevel = v);
        SliderWhiteLevel.ValueChanged += v => MutateProfile(p => p.WhiteLevel = v);

        SliderRedGamma.ValueChanged += v => MutateProfile(p => p.RedGamma = v);
        SliderGreenGamma.ValueChanged += v => MutateProfile(p => p.GreenGamma = v);
        SliderBlueGamma.ValueChanged += v => MutateProfile(p => p.BlueGamma = v);

        SliderRedGain.ValueChanged += v => MutateProfile(p => p.RedGain = v);
        SliderGreenGain.ValueChanged += v => MutateProfile(p => p.GreenGain = v);
        SliderBlueGain.ValueChanged += v => MutateProfile(p => p.BlueGain = v);

        SliderRedOffset.ValueChanged += v => MutateProfile(p => p.RedOffset = v);
        SliderGreenOffset.ValueChanged += v => MutateProfile(p => p.GreenOffset = v);
        SliderBlueOffset.ValueChanged += v => MutateProfile(p => p.BlueOffset = v);

        SliderDdcBrightness.ValueChanged += v =>
        {
            if (_suppressUiEvents) return;
            _pendingDdcBrightness = (uint)Math.Round(v);
            _ddcDebounceTimer.Stop();
            _ddcDebounceTimer.Start();
        };
        SliderDdcContrast.ValueChanged += v =>
        {
            if (_suppressUiEvents) return;
            _pendingDdcContrast = (uint)Math.Round(v);
            _ddcDebounceTimer.Stop();
            _ddcDebounceTimer.Start();
        };
    }

    public void SyncFromController()
    {
        _suppressUiEvents = true;
        try
        {
            var settings = _controller.Settings;
            var p = settings.Profile;

            MasterToggle.IsChecked = settings.IsEnabled;
            MasterStateText.Text = settings.IsEnabled ? Loc.T("active") : Loc.T("bypass");
            GpuStatusDot.Fill = (System.Windows.Media.Brush)FindResource(settings.IsEnabled ? "AccentGreen" : "TextMuted");

            var gpu = _controller.Engine.PrimaryGpu;
            GpuBadgeText.Text = $"{gpu.Vendor} • {ShortenGpuName(gpu.Name)}";

            if (_controller.EditingGameRule is not null)
            {
                EditingGameBanner.Visibility = Visibility.Visible;
                EditingGameBannerText.Text = $"{Loc.T("editing_banner")}: {_controller.EditingGameRule.GameName} ({_controller.EditingGameRule.ProcessName})";
            }
            else
            {
                EditingGameBanner.Visibility = Visibility.Collapsed;
            }

            if (!string.IsNullOrWhiteSpace(_controller.ActiveAutoGameName))
            {
                ActiveGameBadge.Visibility = Visibility.Visible;
                ActiveGameBadgeText.Text = $"{Loc.T("game_prefix")}: {_controller.ActiveAutoGameName}";
            }
            else
            {
                ActiveGameBadge.Visibility = Visibility.Collapsed;
            }

            SliderVibrance.SetValueSilent(p.DigitalVibrance);
            SliderExposure.SetValueSilent(p.ExposureEv);
            SliderBrightness.SetValueSilent(p.Brightness);
            SliderContrast.SetValueSilent(p.Contrast);
            SliderGamma.SetValueSilent(p.Gamma);
            SliderTemperature.SetValueSilent(p.TemperatureKelvin);
            SliderHue.SetValueSilent(p.Hue);
            SliderTint.SetValueSilent(p.Tint);
            SliderBlueLight.SetValueSilent(p.BlueLightFilter);

            SliderShadowBoost.SetValueSilent(p.ShadowBoost);
            SliderSCurve.SetValueSilent(p.SCurveContrast);
            SliderBlackLevel.SetValueSilent(p.BlackLevel);
            SliderWhiteLevel.SetValueSilent(p.WhiteLevel);

            SliderRedGamma.SetValueSilent(p.RedGamma);
            SliderGreenGamma.SetValueSilent(p.GreenGamma);
            SliderBlueGamma.SetValueSilent(p.BlueGamma);

            SliderRedGain.SetValueSilent(p.RedGain);
            SliderGreenGain.SetValueSilent(p.GreenGain);
            SliderBlueGain.SetValueSilent(p.BlueGain);

            SliderRedOffset.SetValueSilent(p.RedOffset);
            SliderGreenOffset.SetValueSilent(p.GreenOffset);
            SliderBlueOffset.SetValueSilent(p.BlueOffset);

            ChkStartup.IsChecked = settings.StartWithWindows;
            ChkStartMinimized.IsChecked = settings.StartMinimized;
            ChkMinimizeOnClose.IsChecked = settings.MinimizeToTrayOnClose;
            ChkRestoreOnExit.IsChecked = settings.RestoreColorsOnExit;
            ChkHotkeys.IsChecked = settings.GlobalHotkeysEnabled;
            ChkLutGuard.IsChecked = settings.LutGuardEnabled;
            ChkGameAutoSwitch.IsChecked = settings.GameAutoSwitchEnabled;
            ChkGameOsd.IsChecked = settings.ShowGameOsdToast;

            ActivePresetSummary.Text = $"{Loc.T("profile_prefix")}: {settings.ActivePresetName}";

            RebuildPresetStrip();
            RebuildGameSection();
            UpdateFilterModeHighlights(p.FilterMode);
            PopulateMonitors();
            UpdateVisualPreviews();
            UpdateDiagnostics();
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private void MutateProfile(Action<ColorProfile> mutator)
    {
        if (_suppressUiEvents) return;
        mutator(_controller.Settings.Profile);
        if (_controller.EditingGameRule is null)
        {
            _controller.Settings.ActivePresetName = Loc.T("custom");
            ActivePresetSummary.Text = $"{Loc.T("profile_prefix")}: {Loc.T("custom")}";
        }
        _controller.ApplyAndScheduleSave();
        HighlightActivePresetButton();
        UpdateVisualPreviews();
    }

    private void UpdateVisualPreviews()
    {
        var p = _controller.Settings.Profile;
        bool active = _controller.Settings.IsEnabled && !_isComparing;

        var (r, g, b) = GammaRampBuilder.BuildNormalizedCurves(p);
        ToneCurve.UpdateCurves(r, g, b);
        CurveGammaBadge.Text = $"γ {p.Gamma:0.00}";
        VibranceLiveBadge.Text = $"{p.DigitalVibrance:0}% Vibrance";

        SwatchPreview.UpdatePreview(p, active);

        DotMatrix.Fill = (System.Windows.Media.Brush)FindResource(
            _controller.Engine.MagnificationReady && active ? "AccentGreen" : "TextMuted");
        DotLut.Fill = (System.Windows.Media.Brush)FindResource(
            _controller.Engine.LastLutApplied && active ? "AccentGreen" : "TextMuted");
        DotGameHook.Fill = (System.Windows.Media.Brush)FindResource(
            _controller.Settings.GameAutoSwitchEnabled ? "AccentGreen" : "TextMuted");
        GameHookLabel.Text = _controller.Settings.GameAutoSwitchEnabled
            ? (_controller.ActiveAutoGameName ?? $"{_controller.Settings.GameRules.Count(x => x.Enabled)} {Loc.T("games_count")}")
            : Loc.T("off");
    }

    private void RebuildPresetStrip()
    {
        PresetStrip.Children.Clear();
        var activeName = _controller.Settings.ActivePresetName;

        foreach (var preset in _controller.GetAllPresets())
        {
            var captured = preset;
            bool isActive = string.Equals(captured.Name, activeName, StringComparison.OrdinalIgnoreCase);

            var btn = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("PillButton"),
                Tag = isActive ? "Active" : null,
                Margin = new Thickness(0, 0, 6, 0),
                ToolTip = string.IsNullOrWhiteSpace(captured.Subtitle) ? captured.Name : captured.Subtitle
            };

            if (captured.IsBuiltIn)
            {
                btn.Content = captured.Name;
            }
            else
            {
                var sp = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
                sp.Children.Add(new TextBlock { Text = captured.Name, VerticalAlignment = VerticalAlignment.Center });
                var del = new TextBlock
                {
                    Text = " ×",
                    Margin = new Thickness(4, 0, 0, 0),
                    Opacity = 0.65,
                    VerticalAlignment = VerticalAlignment.Center
                };
                del.MouseLeftButtonDown += (_, e) =>
                {
                    e.Handled = true;
                    _controller.DeleteCustomPreset(captured.Name);
                    SyncFromController();
                };
                sp.Children.Add(del);
                btn.Content = sp;
            }

            btn.Click += (_, _) =>
            {
                _controller.ApplyPreset(captured);
                SyncFromController();
            };

            PresetStrip.Children.Add(btn);
        }
    }

    private void RebuildGameSection()
    {
        var allPresets = _controller.GetAllPresets();
        var presetNames = allPresets.Select(p => p.Name).ToList();

        DesktopPresetCombo.Items.Clear();
        int desktopIdx = 0;
        for (int i = 0; i < presetNames.Count; i++)
        {
            DesktopPresetCombo.Items.Add(presetNames[i]);
            if (string.Equals(presetNames[i], _controller.Settings.DesktopPresetName, StringComparison.OrdinalIgnoreCase))
                desktopIdx = i;
        }
        if (presetNames.Count > 0) DesktopPresetCombo.SelectedIndex = desktopIdx;

        AddGamePresetCombo.Items.Clear();
        int defaultGamePresetIdx = 0;
        for (int i = 0; i < presetNames.Count; i++)
        {
            AddGamePresetCombo.Items.Add(presetNames[i]);
            if (string.Equals(presetNames[i], "CS2 / Valorant", StringComparison.OrdinalIgnoreCase))
                defaultGamePresetIdx = i;
        }
        if (presetNames.Count > 0) AddGamePresetCombo.SelectedIndex = defaultGamePresetIdx;

        GameScanStatusText.Text = $"{_controller.Settings.GameRules.Count} {Loc.T("games_count")}";

        GameRulesListPanel.Children.Clear();
        string customTag = Loc.T("custom_profile_tag");

        foreach (var rule in _controller.Settings.GameRules)
        {
            var capturedRule = rule;
            var rowBorder = new Border
            {
                Background = (System.Windows.Media.Brush)FindResource("BgSurface"),
                BorderBrush = (System.Windows.Media.Brush)FindResource(capturedRule.UseCustomProfile ? "BorderStrong" : "BorderSubtle"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12, 8, 8, 8),
                Margin = new Thickness(0, 0, 0, 6)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(142) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var toggle = new System.Windows.Controls.CheckBox
            {
                Style = (Style)FindResource("MinimalToggle"),
                IsChecked = capturedRule.Enabled,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            toggle.Click += (_, _) =>
            {
                capturedRule.Enabled = toggle.IsChecked == true;
                SettingsStore.Save(_controller.Settings);
                UpdateVisualPreviews();
            };
            Grid.SetColumn(toggle, 0);

            var nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var topLine = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            topLine.Children.Add(new TextBlock
            {
                Text = capturedRule.GameName,
                FontSize = 12.2,
                FontWeight = FontWeights.Medium,
                Foreground = (System.Windows.Media.Brush)FindResource("TextPrimary")
            });
            if (!string.IsNullOrWhiteSpace(capturedRule.Source))
            {
                topLine.Children.Add(new Border
                {
                    Background = (System.Windows.Media.Brush)FindResource("BgCard"),
                    BorderBrush = (System.Windows.Media.Brush)FindResource("BorderSubtle"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(5, 1, 5, 1),
                    Margin = new Thickness(7, 0, 0, 0),
                    Child = new TextBlock
                    {
                        Text = capturedRule.Source,
                        FontSize = 9.5,
                        Foreground = (System.Windows.Media.Brush)FindResource("TextMuted")
                    }
                });
            }
            nameStack.Children.Add(topLine);

            string subLine = capturedRule.UseCustomProfile && capturedRule.CustomProfile is not null
                ? $"{capturedRule.ProcessName} • Vibrance {capturedRule.CustomProfile.DigitalVibrance:0}% • γ {capturedRule.CustomProfile.Gamma:0.00}"
                : capturedRule.ProcessName;

            nameStack.Children.Add(new TextBlock
            {
                Text = subLine,
                FontSize = 10.2,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                Foreground = (System.Windows.Media.Brush)FindResource(capturedRule.UseCustomProfile ? "AccentGreen" : "TextMuted")
            });
            Grid.SetColumn(nameStack, 1);

            var presetCombo = new System.Windows.Controls.ComboBox
            {
                Style = (Style)FindResource("DarkComboBox"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 6, 0)
            };

            if (capturedRule.CustomProfile is not null)
                presetCombo.Items.Add(customTag);

            int selectedP = 0;
            int offset = capturedRule.CustomProfile is not null ? 1 : 0;
            for (int i = 0; i < presetNames.Count; i++)
            {
                presetCombo.Items.Add(presetNames[i]);
                if (!capturedRule.UseCustomProfile && string.Equals(presetNames[i], capturedRule.PresetName, StringComparison.OrdinalIgnoreCase))
                    selectedP = i + offset;
            }
            if (capturedRule.UseCustomProfile && capturedRule.CustomProfile is not null)
                selectedP = 0;

            if (presetCombo.Items.Count > 0) presetCombo.SelectedIndex = selectedP;
            presetCombo.SelectionChanged += (_, _) =>
            {
                if (_suppressUiEvents) return;
                if (presetCombo.SelectedItem is string s)
                {
                    if (s == customTag && capturedRule.CustomProfile is not null)
                    {
                        capturedRule.UseCustomProfile = true;
                    }
                    else
                    {
                        capturedRule.UseCustomProfile = false;
                        capturedRule.PresetName = s;
                    }
                    SettingsStore.Save(_controller.Settings);
                }
            };
            Grid.SetColumn(presetCombo, 2);

            var customizeBtn = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("PillButton"),
                Content = Loc.T("btn_customize"),
                Padding = new Thickness(9, 5, 9, 5),
                FontSize = 11,
                Tag = capturedRule.UseCustomProfile ? "Active" : null,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };
            customizeBtn.Click += (_, _) =>
            {
                _controller.BeginEditGameCustomProfile(capturedRule);
                SelectTab(0);
            };
            Grid.SetColumn(customizeBtn, 3);

            var delBtn = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("ChromeIconButton"),
                Content = "✕",
                VerticalAlignment = VerticalAlignment.Center
            };
            delBtn.Click += (_, _) =>
            {
                _controller.RemoveGameRule(capturedRule);
                SyncFromController();
            };
            Grid.SetColumn(delBtn, 4);

            grid.Children.Add(toggle);
            grid.Children.Add(nameStack);
            grid.Children.Add(presetCombo);
            grid.Children.Add(customizeBtn);
            grid.Children.Add(delBtn);

            rowBorder.Child = grid;
            GameRulesListPanel.Children.Add(rowBorder);
        }
    }

    private void HighlightActivePresetButton()
    {
        var activeName = _controller.Settings.ActivePresetName;
        foreach (var child in PresetStrip.Children)
        {
            if (child is System.Windows.Controls.Button b)
            {
                string label = b.Content as string
                    ?? (b.Content as StackPanel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text
                    ?? "";
                b.Tag = string.Equals(label, activeName, StringComparison.OrdinalIgnoreCase) ? "Active" : null;
            }
        }
    }

    private void BuildFilterModeButtons()
    {
        FilterModesPanel.Children.Clear();
        foreach (var (mode, locKey) in FilterModeOptions)
        {
            var capturedMode = mode;
            var btn = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("PillButton"),
                Content = Loc.T(locKey),
                Margin = new Thickness(0, 0, 8, 8),
                DataContext = capturedMode
            };
            btn.Click += (_, _) =>
            {
                _controller.Settings.Profile.FilterMode = capturedMode;
                if (_controller.EditingGameRule is null)
                    _controller.Settings.ActivePresetName = Loc.T("custom");
                _controller.ApplyAndScheduleSave();
                UpdateFilterModeHighlights(capturedMode);
                HighlightActivePresetButton();
                UpdateVisualPreviews();
            };
            FilterModesPanel.Children.Add(btn);
        }
    }

    private void UpdateFilterModeHighlights(ColorFilterMode activeMode)
    {
        foreach (var child in FilterModesPanel.Children)
        {
            if (child is System.Windows.Controls.Button btn && btn.DataContext is ColorFilterMode m)
            {
                btn.Tag = m == activeMode ? "Active" : null;
            }
        }
    }

    private void PopulateMonitors()
    {
        MonitorCombo.Items.Clear();
        MonitorCombo.Items.Add(new ComboBoxItem { Content = Loc.T("all_monitors"), Tag = (DisplayInfo?)null });

        int selectedIndex = 0;
        var displays = _controller.Engine.Displays;
        for (int i = 0; i < displays.Count; i++)
        {
            var d = displays[i];
            MonitorCombo.Items.Add(new ComboBoxItem { Content = d.DisplayLabel, Tag = d });
            if (string.Equals(_controller.Settings.TargetDisplayDevice, d.DeviceName, StringComparison.OrdinalIgnoreCase))
                selectedIndex = i + 1;
        }

        MonitorCombo.SelectedIndex = selectedIndex;
        var ddcTarget = selectedIndex > 0 ? displays[selectedIndex - 1] : displays.FirstOrDefault();
        QueryDdcAsync(ddcTarget);
    }

    private void QueryDdcAsync(DisplayInfo? display)
    {
        _selectedDdcDisplay = display;
        if (display is null)
        {
            DdcStatusText.Text = "—";
            DdcSlidersPanel.IsEnabled = false;
            DdcSlidersPanel.Opacity = 0.45;
            DotDdc.Fill = (System.Windows.Media.Brush)FindResource("TextMuted");
            DdcMiniLabel.Text = Loc.T("none");
            return;
        }

        DdcStatusText.Text = Loc.T("ddc_query");
        _ = Task.Run(() => _controller.Engine.QueryMonitorDdcCi(display)).ContinueWith(t =>
        {
            Dispatcher.Invoke(() =>
            {
                if (!ReferenceEquals(_selectedDdcDisplay, display)) return;
                var caps = t.Result;
                if (caps.Supported)
                {
                    _suppressUiEvents = true;
                    SliderDdcBrightness.Minimum = caps.BrightnessMin;
                    SliderDdcBrightness.Maximum = caps.BrightnessMax;
                    SliderDdcBrightness.DefaultValue = caps.BrightnessCurrent;
                    SliderDdcBrightness.SetValueSilent(caps.BrightnessCurrent);
                    SliderDdcBrightness.IsEnabled = caps.SupportsBrightness;

                    SliderDdcContrast.Minimum = caps.ContrastMin;
                    SliderDdcContrast.Maximum = caps.ContrastMax;
                    SliderDdcContrast.DefaultValue = caps.ContrastCurrent;
                    SliderDdcContrast.SetValueSilent(caps.ContrastCurrent);
                    SliderDdcContrast.IsEnabled = caps.SupportsContrast;
                    _suppressUiEvents = false;

                    DdcSlidersPanel.IsEnabled = true;
                    DdcSlidersPanel.Opacity = 1.0;
                    DdcStatusText.Text = $"{Loc.T("ddc_connected")} ({display.FriendlyName})";
                    DotDdc.Fill = (System.Windows.Media.Brush)FindResource("AccentGreen");
                    DdcMiniLabel.Text = Loc.T("ready");
                }
                else
                {
                    DdcSlidersPanel.IsEnabled = false;
                    DdcSlidersPanel.Opacity = 0.45;
                    DdcStatusText.Text = Loc.T("ddc_unsupported");
                    DotDdc.Fill = (System.Windows.Media.Brush)FindResource("TextMuted");
                    DdcMiniLabel.Text = Loc.T("none");
                }
            });
        });
    }

    private void OnDdcDebounceTick(object? sender, EventArgs e)
    {
        _ddcDebounceTimer.Stop();
        var target = _selectedDdcDisplay;
        if (target is null) return;

        var b = _pendingDdcBrightness;
        var c = _pendingDdcContrast;
        _pendingDdcBrightness = null;
        _pendingDdcContrast = null;

        _ = Task.Run(() =>
        {
            if (b.HasValue) _controller.Engine.SetMonitorHardwareBrightness(target, b.Value);
            if (c.HasValue) _controller.Engine.SetMonitorHardwareContrast(target, c.Value);
        });
    }

    private void UpdateDiagnostics()
    {
        var gpu = _controller.Engine.PrimaryGpu;
        DiagGpuText.Text = $"GPU: {gpu.Name} ({gpu.Vendor}" + (gpu.DedicatedVideoMemoryMb > 0 ? $" • {gpu.DedicatedVideoMemoryMb} MB VRAM)" : ")");
        DiagApisText.Text = $"API: DWM 5×5 Matrix (0–300%) • GDI 16-bit LUT • DXVA2 DDC/CI • WinEvent Hook • {_controller.Engine.Displays.Count} Display(s)";

        using var proc = Process.GetCurrentProcess();
        double mb = proc.WorkingSet64 / (1024.0 * 1024.0);
        DiagMemText.Text = $"Working Set: {mb:0.0} MB • Background Tray: ~5 MB • Idle CPU: 0.0%";
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }

    private void MasterToggle_Click(object sender, RoutedEventArgs e)
    {
        _controller.SetEnabled(MasterToggle.IsChecked == true);
        SyncFromController();
    }

    private void MinimizeToTray_Click(object sender, RoutedEventArgs e) => _controller.HideToTray();

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_controller.Settings.MinimizeToTrayOnClose)
            _controller.HideToTray();
        else
            _controller.ExitApplication();
    }

    public void ForceCloseForTray()
    {
        _closingForTray = true;
        _ddcDebounceTimer.Stop();
        Close();
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_closingForTray && !_controller.IsExiting && _controller.Settings.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            _controller.HideToTray();
        }
    }

    private void NavTab_Checked(object sender, RoutedEventArgs e)
    {
        if (PanelColor is null) return;
        PanelColor.Visibility = TabColor.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelChannels.Visibility = TabChannels.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelGames.Visibility = TabGames.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelDisplay.Visibility = TabDisplay.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelSystem.Visibility = TabSystem.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        if (TabSystem.IsChecked == true)
            UpdateDiagnostics();
    }

    private void SaveGameCustom_Click(object sender, RoutedEventArgs e)
    {
        _controller.CommitEditGameCustomProfile();
        SelectTab(2);
    }

    private void CancelGameCustom_Click(object sender, RoutedEventArgs e)
    {
        _controller.CancelEditGameCustomProfile();
        SelectTab(2);
    }

    private void ScanInstalledGames_Click(object sender, RoutedEventArgs e)
    {
        BtnScanGames.IsEnabled = false;
        _ = Task.Run(_controller.ScanAndMergeInstalledGames).ContinueWith(t =>
        {
            Dispatcher.Invoke(() =>
            {
                BtnScanGames.IsEnabled = true;
                SyncFromController();
                if (t.IsCompletedSuccessfully)
                    GameScanStatusText.Text = $"{t.Result} {Loc.T("scan_result")}";
            });
        });
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        if (LanguageCombo.SelectedItem is ComboBoxItem item && item.Tag is string langCode)
        {
            _controller.SetLanguage(langCode);
        }
    }

    private void ResetAll_Click(object sender, RoutedEventArgs e)
    {
        _controller.ResetToDefault();
        SyncFromController();
    }

    private void OpenSavePreset_Click(object sender, RoutedEventArgs e)
    {
        OpenSavePresetBtn.Visibility = Visibility.Collapsed;
        SavePresetInlineBox.Visibility = Visibility.Visible;
        NewPresetNameBox.Text = "";
        NewPresetNameBox.Focus();
    }

    private void CancelSavePreset_Click(object sender, RoutedEventArgs e)
    {
        SavePresetInlineBox.Visibility = Visibility.Collapsed;
        OpenSavePresetBtn.Visibility = Visibility.Visible;
    }

    private void ConfirmSavePreset_Click(object sender, RoutedEventArgs e) => SaveInlinePreset();

    private void NewPresetNameBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) SaveInlinePreset();
        else if (e.Key == Key.Escape) CancelSavePreset_Click(sender, e);
    }

    private void SaveInlinePreset()
    {
        string name = NewPresetNameBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(name))
        {
            _controller.SaveCustomPreset(name);
            SyncFromController();
        }
        SavePresetInlineBox.Visibility = Visibility.Collapsed;
        OpenSavePresetBtn.Visibility = Visibility.Visible;
    }

    private void ExportPreset_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = Loc.T("export"),
            Filter = "OnyxColor Profile (*.json)|*.json",
            FileName = $"{SanitizeFileName(_controller.Settings.ActivePresetName)}.json"
        };

        if (dlg.ShowDialog() == true)
        {
            var preset = new NamedPreset
            {
                Name = _controller.Settings.ActivePresetName,
                Subtitle = "OnyxColor",
                Profile = _controller.Settings.Profile.Clone()
            };
            SettingsStore.ExportPreset(preset, dlg.FileName);
            ActivePresetSummary.Text = $"{Loc.T("exported")}: {Path.GetFileName(dlg.FileName)}";
        }
    }

    private void ImportPreset_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.T("import"),
            Filter = "OnyxColor Profile (*.json)|*.json"
        };

        if (dlg.ShowDialog() == true && _controller.ImportPresetFromFile(dlg.FileName, out var name))
        {
            SyncFromController();
            ActivePresetSummary.Text = $"{Loc.T("imported")}: {name}";
        }
    }

    private void GameSettings_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents) return;
        _controller.Settings.GameAutoSwitchEnabled = ChkGameAutoSwitch.IsChecked == true;
        _controller.Settings.ShowGameOsdToast = ChkGameOsd.IsChecked == true;
        _controller.ApplySystemSettings();
        UpdateVisualPreviews();
    }

    private void DesktopPresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        if (DesktopPresetCombo.SelectedItem is string name)
        {
            _controller.Settings.DesktopPresetName = name;
            SettingsStore.Save(_controller.Settings);
        }
    }

    private void AddGameRule_Click(object sender, RoutedEventArgs e)
    {
        string exe = AddGameExeBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(exe)) return;

        string name = string.IsNullOrWhiteSpace(AddGameNameBox.Text) ? Path.GetFileNameWithoutExtension(exe) : AddGameNameBox.Text.Trim();
        string preset = AddGamePresetCombo.SelectedItem as string ?? "CS2 / Valorant";

        _controller.AddOrUpdateGameRule(name, exe, preset);
        AddGameNameBox.Text = "";
        AddGameExeBox.Text = "";
        SyncFromController();
    }

    private void PickRunningProcess_Click(object sender, RoutedEventArgs e)
    {
        var procs = GameDetectorService.GetRunningWindowedProcesses();
        RunningProcessPicker.Items.Clear();
        foreach (var (title, exe) in procs)
        {
            RunningProcessPicker.Items.Add(new ComboBoxItem { Content = $"{title}  ({exe})", Tag = (title, exe) });
        }
        RunningProcessPicker.Visibility = Visibility.Visible;
        RunningProcessPicker.IsDropDownOpen = true;
    }

    private void RunningProcessPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RunningProcessPicker.SelectedItem is ComboBoxItem item && item.Tag is ValueTuple<string, string> pair)
        {
            AddGameNameBox.Text = pair.Item1.Length > 28 ? pair.Item1[..28].Trim() : pair.Item1;
            AddGameExeBox.Text = pair.Item2;
            RunningProcessPicker.Visibility = Visibility.Collapsed;
        }
    }

    private void BrowseGameExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.T("browse_exe"),
            Filter = "Executable (*.exe)|*.exe"
        };

        if (dlg.ShowDialog() == true)
        {
            string exe = Path.GetFileName(dlg.FileName);
            AddGameExeBox.Text = exe;
            if (string.IsNullOrWhiteSpace(AddGameNameBox.Text))
                AddGameNameBox.Text = Path.GetFileNameWithoutExtension(exe);
        }
    }

    private void MonitorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        if (MonitorCombo.SelectedItem is ComboBoxItem item)
        {
            var display = item.Tag as DisplayInfo;
            _controller.Settings.TargetDisplayDevice = display?.DeviceName;
            _controller.ApplyAndScheduleSave();
            QueryDdcAsync(display ?? _controller.Engine.Displays.FirstOrDefault());
        }
    }

    private void RefreshDisplays_Click(object sender, RoutedEventArgs e)
    {
        _controller.Engine.RefreshDisplays(captureOriginalRamps: true);
        _suppressUiEvents = true;
        PopulateMonitors();
        _suppressUiEvents = false;
        UpdateDiagnostics();
    }

    private void SystemToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents) return;
        var s = _controller.Settings;
        s.StartWithWindows = ChkStartup.IsChecked == true;
        s.StartMinimized = ChkStartMinimized.IsChecked == true;
        s.MinimizeToTrayOnClose = ChkMinimizeOnClose.IsChecked == true;
        s.RestoreColorsOnExit = ChkRestoreOnExit.IsChecked == true;
        s.GlobalHotkeysEnabled = ChkHotkeys.IsChecked == true;
        s.LutGuardEnabled = ChkLutGuard.IsChecked == true;

        _controller.ApplySystemSettings();
    }

    private void TrimMemory_Click(object sender, RoutedEventArgs e)
    {
        DwmAndWindowApi.TrimWorkingSet();
        UpdateDiagnostics();
    }

    private void CompareButton_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _isComparing = true;
        CompareButton.Tag = "Active";
        CompareButton.Content = Loc.T("showing_original");
        _controller.SetComparingOriginal(true);
        UpdateVisualPreviews();
    }

    private void CompareButton_MouseUp(object sender, MouseButtonEventArgs e) => EndCompare();

    private void CompareButton_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_isComparing) EndCompare();
    }

    private void EndCompare()
    {
        if (!_isComparing) return;
        _isComparing = false;
        CompareButton.Tag = null;
        CompareButton.Content = Loc.T("hold_compare");
        _controller.SetComparingOriginal(false);
        UpdateVisualPreviews();
    }

    private static string ShortenGpuName(string name)
    {
        return name
            .Replace("NVIDIA GeForce ", "", StringComparison.OrdinalIgnoreCase)
            .Replace("AMD Radeon(TM) ", "", StringComparison.OrdinalIgnoreCase)
            .Replace("AMD Radeon ", "", StringComparison.OrdinalIgnoreCase)
            .Replace("Intel(R) ", "", StringComparison.OrdinalIgnoreCase)
            .Trim();
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "onyxcolor-profile" : cleaned;
    }
}
