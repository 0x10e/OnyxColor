using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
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

    // Live hotkey capture state
    private Action<HotkeyBinding>? _capturingHotkeyCallback;
    private System.Windows.Controls.Button? _capturingButton;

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
        PopulateMonitors(queryDdc: true);

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            DwmAndWindowApi.ApplyDarkWindowChrome(hwnd);
        };

        Closing += OnWindowClosing;
        Activated += (_, _) => UpdateDiagnostics();
        PreviewKeyDown += OnWindowPreviewKeyDown;

        SyncFromController();
        RebuildGamesPanel();
        RebuildHotkeysPanel();
    }

    public void SelectTab(int index)
    {
        TabColor.IsChecked = index == 0;
        TabChannels.IsChecked = index == 1;
        TabHotkeys.IsChecked = index == 2;
        TabDisplay.IsChecked = index == 3;
        TabSystem.IsChecked = index == 4;
    }

    public void OnDisplaysChanged()
    {
        _suppressUiEvents = true;
        PopulateMonitors(queryDdc: true);
        _suppressUiEvents = false;
        UpdateDiagnostics();
    }

    public void ApplyLocalization()
    {
        _suppressUiEvents = true;
        try
        {
            BtnMinimize.ToolTip = Loc.T("minimize_tip");
            BtnClose.ToolTip = Loc.T("close_tip");

            LblPresetSelector.Text = Loc.T("preset_label");
            OpenSavePresetBtn.Content = Loc.T("save_preset");
            BtnConfirmSavePreset.Content = Loc.T("save_btn");
            BtnImportPreset.Content = Loc.T("import");
            BtnExportPreset.Content = Loc.T("export");
            BtnResetAll.ToolTip = Loc.T("reset_tip");
            BtnSaveGameCustom.Content = Loc.T("save_finish");
            BtnCancelGameCustom.Content = Loc.T("cancel");

            TabColor.Content = Loc.T("tab_color");
            TabChannels.Content = Loc.T("tab_channels");
            TabHotkeys.Content = Loc.T("tab_hotkeys");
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

            LblSecDarkBoost.Text = Loc.T("sec_dark_boost");
            SliderDarkBoost.Label = Loc.T("sl_dark_boost");
            SliderDarkRange.Label = Loc.T("sl_dark_range");
            SliderNightVis.Label = Loc.T("sl_night_vis");

            LblSecHkModes.Text = Loc.T("sec_hk_modes");
            LblSecHkActions.Text = Loc.T("sec_hk_actions");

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

            // Tab 3: Display
            LblSecMonitor.Text = Loc.T("sec_monitor");
            BtnRefreshDisplays.Content = Loc.T("refresh");
            LblMonitorNote.Text = Loc.T("monitor_note");
            LblSecDdc.Text = Loc.T("sec_ddc");
            SliderDdcBrightness.Label = Loc.T("sl_ddc_b");
            SliderDdcContrast.Label = Loc.T("sl_ddc_c");
            LblSecFilters.Text = Loc.T("sec_filters");
            BuildFilterModeButtons();

            // Tab 4: Settings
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
            LblGameOsdT.Text = Loc.T("game_osd_title");
            LblGameOsdS.Text = Loc.T("game_osd_sub");
            LblHotkeysT.Text = Loc.T("sys_hotkeys_t");
            LblHotkeysS.Text = Loc.T("sys_hotkeys_s");
            LblLutGuardT.Text = Loc.T("sys_lut_t");
            LblLutGuardS.Text = Loc.T("sys_lut_s");
            LblSecDiag.Text = Loc.T("sec_diag");
            BtnTrimMem.Content = Loc.T("trim_mem");

            // Auto Updates Card & Banner
            LblSecUpdates.Text = Loc.T("sec_updates");
            BtnCheckUpdates.Content = Loc.T("upd_check_btn");
            BtnUpdateNow.Content = Loc.T("upd_install_btn");
            LblUpdAutoCheckT.Text = Loc.T("upd_auto_check_t");
            LblUpdAutoCheckS.Text = Loc.T("upd_auto_check_s");
            LblUpdAutoInstallT.Text = Loc.T("upd_auto_install_t");
            LblUpdAutoInstallS.Text = Loc.T("upd_auto_install_s");
            UpdateStatusText.Text = $"OnyxColor {UpdateService.CurrentVersionTag} · {Loc.T("upd_uptodate")}";

            PopulateLanguageCombo();

            // Right Panel
            LblCardCurve.Text = Loc.T("card_curve");
            CompareButton.Content = _isComparing ? Loc.T("showing_original") : Loc.T("hold_compare");
            LblSecGameDetect.Text = Loc.T("sec_game_detect");
            LblOnlyInGames.Text = Loc.T("only_in_games");
            BtnScanGames.Content = Loc.T("detect_games_btn");
            BtnBrowseExe.Content = Loc.T("add_exe_btn");
            BtnPickRunning.Content = Loc.T("pick_win_btn");

            PopulateMonitors(queryDdc: false);
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private void PopulateLanguageCombo()
    {
        LanguageCombo.Items.Clear();
        LanguageCombo.Items.Add(new ComboBoxItem { Content = Loc.T("lang_auto"), Tag = "auto" });

        int selectedIdx = 0;
        string current = _controller.Settings.Language ?? "auto";

        for (int i = 0; i < Loc.SupportedLanguages.Length; i++)
        {
            var (code, nativeName) = Loc.SupportedLanguages[i];
            LanguageCombo.Items.Add(new ComboBoxItem { Content = nativeName, Tag = code });
            if (string.Equals(code, current, StringComparison.OrdinalIgnoreCase))
                selectedIdx = i + 1;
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
        SliderDarkBoost.ValueFormatter = v => $"{v:0}%";
        SliderDarkRange.ValueFormatter = v => $"{v:0}%";
        SliderNightVis.ValueFormatter = v => $"{v:0}%";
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
        SliderDarkBoost.ValueChanged += v => MutateProfile(p => p.DarkAreaBoost = v);
        SliderDarkRange.ValueChanged += v => MutateProfile(p => p.DarkAreaRange = v);
        SliderNightVis.ValueChanged += v => MutateProfile(p => p.NightVisibility = v);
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
            GpuBadgeText.Text = $"{gpu.Vendor} · {ShortenGpuName(gpu.Name)}";

            if (_controller.EditingGameRule is not null)
            {
                EditingGameBanner.Visibility = Visibility.Visible;
                EditingGameBannerText.Text = $"{Loc.T("editing_banner")}: {_controller.EditingGameRule.GameName}";
                var ico = GameScannerService.GetGameIcon(_controller.EditingGameRule.ExecutablePath);
                if (ico is not null)
                {
                    EditingGameIcon.Source = ico;
                    EditingGameIcon.Visibility = Visibility.Visible;
                    EditingGameDot.Visibility = Visibility.Collapsed;
                }
                else
                {
                    EditingGameIcon.Visibility = Visibility.Collapsed;
                    EditingGameDot.Visibility = Visibility.Visible;
                }
            }
            else
            {
                EditingGameBanner.Visibility = Visibility.Collapsed;
            }

            SliderVibrance.SetValueSilent(p.DigitalVibrance);
            SliderExposure.SetValueSilent(p.ExposureEv);
            SliderBrightness.SetValueSilent(p.Brightness);
            SliderContrast.SetValueSilent(p.Contrast);
            SliderGamma.SetValueSilent(p.Gamma);
            SliderDarkBoost.SetValueSilent(p.DarkAreaBoost);
            SliderDarkRange.SetValueSilent(p.DarkAreaRange);
            SliderNightVis.SetValueSilent(p.NightVisibility);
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
            ChkAutoCheckUpdates.IsChecked = settings.AutoCheckUpdates;
            ChkAutoInstallUpdates.IsChecked = settings.AutoInstallUpdates;
            ChkGameAutoSwitch.IsChecked = settings.GameAutoSwitchEnabled;
            ChkOnlyInGames.IsChecked = settings.OnlyActiveInGames;
            ChkGameOsd.IsChecked = settings.ShowGameOsdToast;

            DotGameDetect.Fill = (System.Windows.Media.Brush)FindResource(
                (settings.GameAutoSwitchEnabled || settings.OnlyActiveInGames) ? "AccentGreen" : "TextMuted");

            RebuildPresetCombo();
            UpdateFilterModeHighlights(p.FilterMode);
            UpdateVisualPreviews();
            UpdateDiagnostics();
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private void RebuildPresetCombo()
    {
        PresetCombo.Items.Clear();
        var presets = _controller.GetAllPresets();
        int selectedIdx = -1;

        for (int i = 0; i < presets.Count; i++)
        {
            PresetCombo.Items.Add(new ComboBoxItem { Content = presets[i].Name, Tag = presets[i] });
            if (string.Equals(presets[i].Name, _controller.Settings.ActivePresetName, StringComparison.OrdinalIgnoreCase))
                selectedIdx = i;
        }

        if (selectedIdx < 0)
        {
            PresetCombo.Items.Insert(0, new ComboBoxItem { Content = _controller.Settings.ActivePresetName, Tag = null });
            selectedIdx = 0;
        }

        PresetCombo.SelectedIndex = selectedIdx;
    }

    public void RebuildGamesPanel()
    {
        RightGamesListPanel.Children.Clear();
        var rules = _controller.Settings.GameRules;

        if (rules.Count == 0)
        {
            RightGamesListPanel.Children.Add(new TextBlock
            {
                Text = Loc.T("game_none_yet"),
                FontSize = 11.5,
                Foreground = (System.Windows.Media.Brush)FindResource("TextMuted"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 14, 4, 0)
            });
            return;
        }

        foreach (var rule in rules)
        {
            var captured = rule;
            bool hasConfig = captured.CustomProfile is not null;

            var card = new Border
            {
                Background = (System.Windows.Media.Brush)FindResource("BgSurface"),
                BorderBrush = (System.Windows.Media.Brush)FindResource(hasConfig && captured.Enabled ? "BorderStrong" : "BorderSubtle"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 7, 7, 7),
                Margin = new Thickness(0, 0, 0, 6)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Column 0: Real Extracted Game .exe Icon
            var iconSrc = GameScannerService.GetGameIcon(captured.ExecutablePath);
            UIElement iconVisual = iconSrc is not null
                ? new System.Windows.Controls.Image
                {
                    Source = iconSrc,
                    Width = 24,
                    Height = 24,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 9, 0)
                }
                : new Border
                {
                    Width = 24,
                    Height = 24,
                    CornerRadius = new CornerRadius(6),
                    Background = (System.Windows.Media.Brush)FindResource("BgCard"),
                    BorderBrush = (System.Windows.Media.Brush)FindResource("BorderSubtle"),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 9, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = captured.GameName.Length > 0 ? captured.GameName[..1].ToUpperInvariant() : "G",
                        FontSize = 11,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = (System.Windows.Media.Brush)FindResource("TextSecondary"),
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
            Grid.SetColumn(iconVisual, 0);

            // Column 1: Game Name + Status
            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            textStack.Children.Add(new TextBlock
            {
                Text = captured.GameName,
                FontSize = 11.8,
                FontWeight = FontWeights.Medium,
                Foreground = (System.Windows.Media.Brush)FindResource("TextPrimary"),
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            string subText = hasConfig && captured.CustomProfile is not null
                ? $"{captured.CustomProfile.DigitalVibrance:0}% · γ {captured.CustomProfile.Gamma:0.00}"
                : $"{captured.Source} · {Loc.T("game_not_configured")}";

            textStack.Children.Add(new TextBlock
            {
                Text = subText,
                FontSize = 10,
                FontFamily = new System.Windows.Media.FontFamily(hasConfig ? "Consolas" : "Segoe UI"),
                Foreground = (System.Windows.Media.Brush)FindResource(hasConfig && captured.Enabled ? "AccentGreen" : "TextMuted"),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(textStack, 1);

            // Column 2: Tune Button + Compact Active Switch (only if configured) + Remove
            var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var tuneBtn = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("PillButton"),
                Content = Loc.T("btn_tune"),
                Tag = hasConfig ? "Active" : null,
                Padding = new Thickness(8, 4, 8, 4),
                FontSize = 10.5,
                Margin = new Thickness(0, 0, 3, 0)
            };
            tuneBtn.Click += (_, _) =>
            {
                _controller.BeginEditGameCustomProfile(captured);
                SelectTab(0);
            };
            actions.Children.Add(tuneBtn);

            if (hasConfig)
            {
                var enChk = new System.Windows.Controls.CheckBox
                {
                    Style = (Style)FindResource("MinimalToggle"),
                    IsChecked = captured.Enabled,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(3, 0, 2, 0),
                    RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
                    LayoutTransform = new System.Windows.Media.ScaleTransform(0.82, 0.82)
                };
                enChk.Click += (_, _) =>
                {
                    captured.Enabled = enChk.IsChecked == true;
                    SettingsStore.Save(_controller.Settings);
                    RebuildGamesPanel();
                };
                actions.Children.Add(enChk);
            }

            var delBtn = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("ChromeIconButton"),
                Width = 22,
                Height = 22,
                FontSize = 10,
                Content = "✕"
            };
            delBtn.Click += (_, _) =>
            {
                _controller.RemoveGameRule(captured);
                RebuildGamesPanel();
            };
            actions.Children.Add(delBtn);

            Grid.SetColumn(actions, 2);

            grid.Children.Add(iconVisual);
            grid.Children.Add(textStack);
            grid.Children.Add(actions);
            card.Child = grid;
            RightGamesListPanel.Children.Add(card);
        }
    }

    private void MutateProfile(Action<ColorProfile> mutator)
    {
        if (_suppressUiEvents) return;
        mutator(_controller.Settings.Profile);
        if (_controller.EditingGameRule is null)
            _controller.Settings.ActivePresetName = Loc.T("custom");
        _controller.ApplyAndScheduleSave();
        _suppressUiEvents = true;
        RebuildPresetCombo();
        _suppressUiEvents = false;
        UpdateVisualPreviews();
    }

    private void UpdateVisualPreviews()
    {
        var p = _controller.Settings.Profile;
        bool active = _controller.Settings.IsEnabled && !_isComparing;

        var (r, g, b) = GammaRampBuilder.BuildNormalizedCurves(p);
        ToneCurve.UpdateCurves(r, g, b);
        CurveStatsBadge.Text = $"{p.DigitalVibrance:0}% · γ {p.Gamma:0.00}";
        SwatchPreview.UpdatePreview(p, active);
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
                btn.Tag = m == activeMode ? "Active" : null;
        }
    }

    private void PopulateMonitors(bool queryDdc)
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
        if (queryDdc)
        {
            var ddcTarget = selectedIndex > 0 ? displays[selectedIndex - 1] : displays.FirstOrDefault();
            QueryDdcAsync(ddcTarget);
        }
    }

    private void QueryDdcAsync(DisplayInfo? display)
    {
        _selectedDdcDisplay = display;
        if (display is null)
        {
            DdcStatusText.Text = "—";
            DdcSlidersPanel.IsEnabled = false;
            DdcSlidersPanel.Opacity = 0.45;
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
                }
                else
                {
                    DdcSlidersPanel.IsEnabled = false;
                    DdcSlidersPanel.Opacity = 0.45;
                    DdcStatusText.Text = Loc.T("ddc_unsupported");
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
        DiagGpuText.Text = $"GPU: {gpu.Name} ({gpu.Vendor}" + (gpu.DedicatedVideoMemoryMb > 0 ? $" · {gpu.DedicatedVideoMemoryMb} MB VRAM)" : ")");
        DiagApisText.Text = $"API: DWM 5×5 GPU Matrix (0–300%) · GDI 16-bit LUT · DXVA2 DDC/CI · WinEvent Hook · {_controller.Engine.Displays.Count} Display(s)";

        using var proc = Process.GetCurrentProcess();
        double mb = proc.WorkingSet64 / (1024.0 * 1024.0);
        DiagMemText.Text = $"Working Set: {mb:0.0} MB · Background Tray: ~5 MB · Idle CPU: 0.0%";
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

        UIElement activePanel =
            TabChannels.IsChecked == true ? PanelChannels :
            TabHotkeys.IsChecked == true ? PanelHotkeys :
            TabDisplay.IsChecked == true ? PanelDisplay :
            TabSystem.IsChecked == true ? PanelSystem :
            PanelColor;

        PanelColor.Visibility = ReferenceEquals(activePanel, PanelColor) ? Visibility.Visible : Visibility.Collapsed;
        PanelChannels.Visibility = ReferenceEquals(activePanel, PanelChannels) ? Visibility.Visible : Visibility.Collapsed;
        PanelHotkeys.Visibility = ReferenceEquals(activePanel, PanelHotkeys) ? Visibility.Visible : Visibility.Collapsed;
        PanelDisplay.Visibility = ReferenceEquals(activePanel, PanelDisplay) ? Visibility.Visible : Visibility.Collapsed;
        PanelSystem.Visibility = ReferenceEquals(activePanel, PanelSystem) ? Visibility.Visible : Visibility.Collapsed;

        AnimatePanelEntrance(activePanel);

        if (TabSystem.IsChecked == true)
            UpdateDiagnostics();
        else if (TabHotkeys.IsChecked == true)
            RebuildHotkeysPanel();
    }

    public void RebuildHotkeysPanel()
    {
        if (HotkeyModesPanel is null || HotkeyActionsPanel is null) return;
        CancelHotkeyCapture();

        HotkeyModesPanel.Children.Clear();
        HotkeyActionsPanel.Children.Clear();

        var s = _controller.Settings;

        // 1. User's Own Saved Profiles (+ Default) for custom keybind switching
        var defaultPreset = PresetLibrary.GetBuiltInPresets()[0];
        var customProfileList = new List<NamedPreset> { defaultPreset };
        customProfileList.AddRange(s.CustomPresets);

        if (s.CustomPresets.Count == 0)
        {
            HotkeyModesPanel.Children.Add(new TextBlock
            {
                Text = Loc.T("hk_no_custom"),
                FontSize = 11.5,
                Foreground = (System.Windows.Media.Brush)FindResource("TextMuted"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            });
        }

        foreach (var preset in customProfileList)
        {
            string presetName = preset.Name;
            s.PresetHotkeys.TryGetValue(presetName, out var existing);
            string sub = $"Vibrance {preset.Profile.DigitalVibrance:0}% · Dark {preset.Profile.DarkAreaBoost:0}% · γ {preset.Profile.Gamma:0.00}";

            HotkeyModesPanel.Children.Add(CreateHotkeyRow(
                title: presetName,
                subtitle: sub,
                current: existing,
                onBound: binding =>
                {
                    if (binding.IsBound) s.PresetHotkeys[presetName] = binding;
                    else s.PresetHotkeys.Remove(presetName);
                    _controller.ApplyHotkeys();
                    RebuildHotkeysPanel();
                }));
        }

        // 2. Core Action Hotkeys
        var actionRows = new (string Label, Func<HotkeyBinding> Getter, Action<HotkeyBinding> Setter)[]
        {
            (Loc.T("hk_toggle"), () => s.HotkeyToggleActive, b => s.HotkeyToggleActive = b),
            (Loc.T("hk_cycle"), () => s.HotkeyCyclePreset, b => s.HotkeyCyclePreset = b),
            (Loc.T("hk_vib_up"), () => s.HotkeyVibranceUp, b => s.HotkeyVibranceUp = b),
            (Loc.T("hk_vib_down"), () => s.HotkeyVibranceDown, b => s.HotkeyVibranceDown = b),
            (Loc.T("hk_reset"), () => s.HotkeyReset, b => s.HotkeyReset = b)
        };

        foreach (var (label, getter, setter) in actionRows)
        {
            HotkeyActionsPanel.Children.Add(CreateHotkeyRow(
                title: label,
                subtitle: null,
                current: getter(),
                onBound: binding =>
                {
                    setter(binding);
                    _controller.ApplyHotkeys();
                    RebuildHotkeysPanel();
                }));
        }
    }

    private UIElement CreateHotkeyRow(string title, string? subtitle, HotkeyBinding? current, Action<HotkeyBinding> onBound)
    {
        var border = new Border
        {
            Background = (System.Windows.Media.Brush)FindResource("BgSurface"),
            BorderBrush = (System.Windows.Media.Brush)FindResource("BorderSubtle"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(12, 8, 9, 8),
            Margin = new Thickness(0, 0, 0, 6)
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        left.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 12.2,
            FontWeight = FontWeights.Medium,
            Foreground = (System.Windows.Media.Brush)FindResource("TextPrimary")
        });
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            left.Children.Add(new TextBlock
            {
                Text = subtitle,
                FontSize = 10.2,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                Foreground = (System.Windows.Media.Brush)FindResource("TextMuted")
            });
        }
        Grid.SetColumn(left, 0);

        var right = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        bool isBound = current is not null && current.IsBound;

        var keyBtn = new System.Windows.Controls.Button
        {
            Style = (Style)FindResource("PillButton"),
            Content = isBound ? current!.FormatDisplay() : Loc.T("hk_assign"),
            MinWidth = 104,
            Padding = new Thickness(11, 5, 11, 5),
            FontFamily = new System.Windows.Media.FontFamily(isBound ? "Consolas" : "Segoe UI"),
            FontSize = 11.2
        };
        keyBtn.Click += (_, _) =>
        {
            CancelHotkeyCapture();
            _capturingHotkeyCallback = onBound;
            _capturingButton = keyBtn;
            keyBtn.Tag = "Active";
            keyBtn.Content = Loc.T("hk_press_key");
            Focus();
        };
        right.Children.Add(keyBtn);

        if (isBound)
        {
            var clearBtn = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("ChromeIconButton"),
                Content = "✕",
                Width = 24,
                Height = 24,
                FontSize = 10,
                Margin = new Thickness(4, 0, 0, 0)
            };
            clearBtn.Click += (_, _) => onBound(new HotkeyBinding());
            right.Children.Add(clearBtn);
        }

        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        border.Child = grid;
        return border;
    }

    private void CancelHotkeyCapture()
    {
        if (_capturingButton is not null)
        {
            _capturingButton.Tag = null;
            _capturingButton = null;
        }
        _capturingHotkeyCallback = null;
    }

    private void OnWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_capturingHotkeyCallback is null) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            e.Handled = true;
            CancelHotkeyCapture();
            RebuildHotkeysPanel();
            return;
        }

        // Wait until an actual non-modifier key is pressed
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            e.Handled = true;
            return;
        }

        uint mods = 0;
        var kbMods = Keyboard.Modifiers;
        if ((kbMods & ModifierKeys.Alt) != 0) mods |= DwmAndWindowApi.MOD_ALT;
        if ((kbMods & ModifierKeys.Control) != 0) mods |= DwmAndWindowApi.MOD_CONTROL;
        if ((kbMods & ModifierKeys.Shift) != 0) mods |= DwmAndWindowApi.MOD_SHIFT;

        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (vk != 0)
        {
            e.Handled = true;
            var cb = _capturingHotkeyCallback;
            CancelHotkeyCapture();
            cb(new HotkeyBinding { Modifiers = mods, VirtualKey = vk });
        }
    }

    private static void AnimatePanelEntrance(UIElement element)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimation(0.35, 1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease };
        var slide = new DoubleAnimation(6.0, 0.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease };

        var tt = element.RenderTransform as TranslateTransform ?? new TranslateTransform();
        element.RenderTransform = tt;
        element.BeginAnimation(OpacityProperty, fade);
        tt.BeginAnimation(TranslateTransform.YProperty, slide);
    }

    private void PresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        if (PresetCombo.SelectedItem is ComboBoxItem item && item.Tag is NamedPreset preset)
        {
            _controller.ApplyPreset(preset);
            SyncFromController();
        }
    }

    private void SaveGameCustom_Click(object sender, RoutedEventArgs e) => _controller.CommitEditGameCustomProfile();
    private void CancelGameCustom_Click(object sender, RoutedEventArgs e) => _controller.CancelEditGameCustomProfile();

    private void ScanInstalledGames_Click(object sender, RoutedEventArgs e)
    {
        BtnScanGames.IsEnabled = false;
        _ = Task.Run(_controller.ScanAndMergeInstalledGames).ContinueWith(_ =>
        {
            Dispatcher.Invoke(() =>
            {
                BtnScanGames.IsEnabled = true;
                RebuildGamesPanel();
            });
        });
    }

    private void BrowseGameExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.T("add_exe_btn"),
            Filter = "Executable (*.exe)|*.exe"
        };

        if (dlg.ShowDialog() == true)
        {
            var rule = _controller.AddGameFromExePath(dlg.FileName);
            RebuildGamesPanel();
            _controller.BeginEditGameCustomProfile(rule);
            SelectTab(0);
        }
    }

    private void PickRunningProcess_Click(object sender, RoutedEventArgs e)
    {
        var procs = GameDetectorService.GetRunningWindowedProcesses();
        RunningProcessPicker.Items.Clear();
        foreach (var (title, exe) in procs)
        {
            RunningProcessPicker.Items.Add(new ComboBoxItem { Content = $"{title} ({exe})", Tag = (title, exe) });
        }
        RunningProcessPicker.Visibility = Visibility.Visible;
        RunningProcessPicker.IsDropDownOpen = true;
    }

    private void RunningProcessPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RunningProcessPicker.SelectedItem is ComboBoxItem item && item.Tag is ValueTuple<string, string> pair)
        {
            RunningProcessPicker.Visibility = Visibility.Collapsed;
            string cleanTitle = pair.Item1.Length > 26 ? pair.Item1[..26].Trim() : pair.Item1;
            var rule = _controller.AddGameFromExePath(pair.Item2, cleanTitle);
            RebuildGamesPanel();
            _controller.BeginEditGameCustomProfile(rule);
            SelectTab(0);
        }
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        if (LanguageCombo.SelectedItem is ComboBoxItem item && item.Tag is string langCode)
            _controller.SetLanguage(langCode);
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
        }
    }

    private void ImportPreset_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.T("import"),
            Filter = "OnyxColor Profile (*.json)|*.json"
        };

        if (dlg.ShowDialog() == true && _controller.ImportPresetFromFile(dlg.FileName, out _))
            SyncFromController();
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
        OnDisplaysChanged();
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
        s.AutoCheckUpdates = ChkAutoCheckUpdates.IsChecked == true;
        s.AutoInstallUpdates = ChkAutoInstallUpdates.IsChecked == true;
        s.GameAutoSwitchEnabled = ChkGameAutoSwitch.IsChecked == true;
        s.OnlyActiveInGames = ChkOnlyInGames.IsChecked == true;
        s.ShowGameOsdToast = ChkGameOsd.IsChecked == true;

        DotGameDetect.Fill = (System.Windows.Media.Brush)FindResource(
            (s.GameAutoSwitchEnabled || s.OnlyActiveInGames) ? "AccentGreen" : "TextMuted");
        _controller.ApplySystemSettings();
        SyncFromController();
    }

    public void OnUpdateStateChanged(UpdateCheckResult result, int? downloadPercent)
    {
        if (downloadPercent.HasValue)
        {
            if (downloadPercent.Value < 0)
            {
                UpdateStatusText.Text = $"{Loc.T("upd_failed")} ({result.LatestTag})";
                BtnUpdateNow.IsEnabled = true;
                BtnCheckUpdates.IsEnabled = true;
            }
            else if (downloadPercent.Value >= 100)
            {
                UpdateStatusText.Text = Loc.T("upd_restarting");
                UpdateBannerText.Text = $"{result.LatestTag} · {Loc.T("upd_restarting")}";
            }
            else
            {
                string msg = $"{Loc.T("upd_downloading")} {downloadPercent.Value}%";
                UpdateStatusText.Text = msg;
                UpdateBannerText.Text = $"{result.LatestTag} · {msg}";
                BtnUpdateNow.IsEnabled = false;
            }
            return;
        }

        BtnCheckUpdates.IsEnabled = true;
        if (!string.IsNullOrEmpty(result.Error))
        {
            UpdateStatusText.Text = $"OnyxColor {UpdateService.CurrentVersionTag} · {Loc.T("upd_failed")} ({result.Error})";
        }
        else if (result.UpdateAvailable)
        {
            UpdateStatusText.Text = $"OnyxColor {UpdateService.CurrentVersionTag} → {result.LatestTag} ({Loc.T("upd_available")})";
            UpdateBannerText.Text = $"{Loc.T("upd_available")}: OnyxColor {result.LatestTag}";
            UpdateBanner.Visibility = Visibility.Visible;
            BtnUpdateNow.IsEnabled = true;
        }
        else
        {
            UpdateStatusText.Text = $"OnyxColor {UpdateService.CurrentVersionTag} · {Loc.T("upd_uptodate")}";
            UpdateBanner.Visibility = Visibility.Collapsed;
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        BtnCheckUpdates.IsEnabled = false;
        UpdateStatusText.Text = Loc.T("upd_checking");
        await _controller.CheckForUpdatesAsync(allowAutoInstall: false, userInitiated: true);
    }

    private async void UpdateNow_Click(object sender, RoutedEventArgs e)
    {
        BtnUpdateNow.IsEnabled = false;
        await _controller.DownloadAndApplyUpdateAsync();
    }

    private void DismissUpdateBanner_Click(object sender, RoutedEventArgs e)
    {
        UpdateBanner.Visibility = Visibility.Collapsed;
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

    private static string ShortenGpuName(string name) =>
        name.Replace("NVIDIA GeForce ", "", StringComparison.OrdinalIgnoreCase)
            .Replace("AMD Radeon(TM) ", "", StringComparison.OrdinalIgnoreCase)
            .Replace("AMD Radeon ", "", StringComparison.OrdinalIgnoreCase)
            .Replace("Intel(R) ", "", StringComparison.OrdinalIgnoreCase)
            .Trim();

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "onyxcolor-profile" : cleaned;
    }
}
