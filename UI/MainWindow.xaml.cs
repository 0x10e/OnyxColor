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
using OnyxColor.UI.Controls;

namespace OnyxColor.UI;

public partial class MainWindow : Window
{
    private readonly AppController _controller;
    private bool _suppressUiEvents;
    private bool _isComparing;
    private bool _closingForTray;
    private bool _ddcBusy;
    private uint _liveDdcBrightness = 50;
    private uint _liveDdcContrast = 50;
    private uint _stagedDdcBrightness = 50;
    private uint _stagedDdcContrast = 50;
    private bool _ddcSupportsBrightness;
    private bool _ddcSupportsContrast;
    private readonly Dictionary<byte, uint> _liveDdcVcp = new();
    private readonly Dictionary<byte, uint> _stagedDdcVcp = new();
    private readonly Dictionary<byte, DdcVcpFeature> _ddcFeatureMeta = new();
    private List<DisplayInfo> _ddcTargets = [];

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
        TabGames.IsChecked = index == 2;
        TabHotkeys.IsChecked = index == 3;
        TabDisplay.IsChecked = index == 4;
        TabSystem.IsChecked = index == 5;
    }

    public void OnDisplaysChanged()
    {
        _suppressUiEvents = true;
        PopulateMonitors(queryDdc: true);
        _suppressUiEvents = false;
        UpdateDiagnostics();
    }

    public void OnAdaptiveDarkTelemetry(double boostPercent, double sceneDarkness)
    {
        UpdateVisualPreviews();
        if (_controller.Settings.Profile.AdaptiveDarkBoost && _controller.ShouldEffectBeActiveNow)
        {
            string badge = boostPercent >= 1.0 ? $"+{boostPercent:0}%" : "0%";
            AdaptiveLiveBadge.Text = $"Auto {badge}";
            AdaptiveRightVal.Text = badge;
            DotAdaptive.Fill = (System.Windows.Media.Brush)FindResource("AccentGreen");
        }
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
            TabHotkeys.Content = Loc.T("tab_hotkeys");
            TabDisplay.Content = Loc.T("tab_display");
            TabSystem.Content = Loc.T("tab_system");

            // Tab 1: Color & Unified Dark-Area Brightening
            LblSecCore.Text = Loc.T("sec_core");
            LblSecCoreHint.Text = Loc.T("sec_core_hint");
            SliderVibrance.Label = Loc.T("sl_vibrance");
            SliderExposure.Label = Loc.T("sl_exposure");
            SliderBrightness.Label = Loc.T("sl_brightness");
            SliderContrast.Label = Loc.T("sl_contrast");
            SliderGamma.Label = Loc.T("sl_gamma");

            LblSecDarkBoost.Text = Loc.T("sec_dark_boost");
            LblAdaptiveDarkT.Text = Loc.T("adaptive_dark_t");
            LblAdaptiveDarkS.Text = Loc.T("adaptive_dark_s");
            SliderAdaptiveMax.Label = Loc.T("sl_adaptive_max");
            SliderDarkBoost.Label = Loc.T("sl_dark_boost");
            SliderDarkRange.Label = Loc.T("sl_dark_range");

            LblSecWb.Text = Loc.T("sec_wb");
            SliderTemperature.Label = Loc.T("sl_temp");
            SliderHue.Label = Loc.T("sl_hue");
            SliderTint.Label = Loc.T("sl_tint");
            SliderBlueLight.Label = Loc.T("sl_bluelight");

            // Tab 2: RGB & Curve
            LblSecLutCurve.Text = Loc.T("sec_lut_curve");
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
            LblSecGameDetect.Text = Loc.T("sec_game_detect");
            LblGameAutoT.Text = Loc.T("game_auto_t");
            LblGameAutoS.Text = Loc.T("game_auto_s");
            LblOnlyInGames.Text = Loc.T("only_in_games");
            LblOnlyInGamesS.Text = Loc.T("only_in_games_s");
            LblScopeGameWinT.Text = Loc.T("scope_game_win_t");
            LblScopeGameWinS.Text = Loc.T("scope_game_win_s");
            BtnScanGames.Content = Loc.T("detect_games_btn");
            BtnBrowseExe.Content = Loc.T("add_exe_btn");
            BtnPickRunning.Content = Loc.T("pick_win_btn");
            LblSecDetectedGames.Text = Loc.T("sec_detected_games");

            // Tab 4: Hotkeys
            LblSecHkModes.Text = Loc.T("sec_hk_modes");
            LblSecHkActions.Text = Loc.T("sec_hk_actions");

            // Tab 5: Display
            LblSecMonitor.Text = Loc.T("sec_monitor");
            BtnRefreshDisplays.Content = Loc.T("refresh");
            LblMonitorNote.Text = Loc.T("monitor_note");
            LblSecDdc.Text = Loc.T("sec_ddc");
            SliderDdcBrightness.Label = Loc.T("sl_ddc_b");
            SliderDdcContrast.Label = Loc.T("sl_ddc_c");
            BtnDdcSaveApply.Content = Loc.T("ddc_save_apply");
            BtnDdcCancel.Content = Loc.T("ddc_cancel");
            BtnDdcBackup.Content = Loc.T("ddc_backup_now");
            BtnDdcRestore.Content = Loc.T("ddc_restore_backup");
            LblSecFilters.Text = Loc.T("sec_filters");
            BuildFilterModeButtons();
            UpdateDdcStagedUi();

            // Tab 6: Settings & Auto Updates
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
            BtnOpenSettingsDir.Content = Loc.T("open_settings_dir");
            BtnTrimMem.Content = Loc.T("trim_mem");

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
            LblEngTitle.Text = Loc.T("eng_title");
            LblEngAdaptive.Text = Loc.T("eng_adaptive");
            CompareButton.Content = _isComparing ? Loc.T("showing_original") : Loc.T("hold_compare");
            LblDoubleClickHint.Text = Loc.T("double_click_hint");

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

        SliderAdaptiveMax.ValueFormatter = v => $"{v:0}%";
        SliderDarkBoost.ValueFormatter = v => $"{v:0}%";
        SliderDarkRange.ValueFormatter = v => $"{v:0}%";

        SliderTemperature.ValueFormatter = v => $"{v:0}K";
        SliderHue.ValueFormatter = v => v > 0 ? $"+{v:0}°" : $"{v:0}°";
        SliderTint.ValueFormatter = v => v > 0 ? $"+{v:0}" : $"{v:0}";
        SliderBlueLight.ValueFormatter = v => $"{v:0}%";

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

        SliderAdaptiveMax.ValueChanged += v => MutateProfile(p => p.AdaptiveDarkMax = v);
        SliderDarkBoost.ValueChanged += v => MutateProfile(p => p.DarkAreaBoost = v);
        SliderDarkRange.ValueChanged += v => MutateProfile(p => p.DarkAreaRange = v);

        SliderTemperature.ValueChanged += v => MutateProfile(p => p.TemperatureKelvin = v);
        SliderHue.ValueChanged += v => MutateProfile(p => p.Hue = v);
        SliderTint.ValueChanged += v => MutateProfile(p => p.Tint = v);
        SliderBlueLight.ValueChanged += v => MutateProfile(p => p.BlueLightFilter = v);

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
            _stagedDdcBrightness = (uint)Math.Round(v);
            _stagedDdcVcp[DdcCiApi.VCP_BRIGHTNESS] = _stagedDdcBrightness;
            UpdateDdcStagedUi();
        };
        SliderDdcContrast.ValueChanged += v =>
        {
            if (_suppressUiEvents) return;
            _stagedDdcContrast = (uint)Math.Round(v);
            _stagedDdcVcp[DdcCiApi.VCP_CONTRAST] = _stagedDdcContrast;
            UpdateDdcStagedUi();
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
                var ico = GameScannerService.GetGameIcon(_controller.EditingGameRule);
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

            ChkAdaptiveDark.IsChecked = p.AdaptiveDarkBoost;
            SliderAdaptiveMax.SetValueSilent(p.AdaptiveDarkMax);
            SliderAdaptiveMax.IsEnabled = p.AdaptiveDarkBoost;
            SliderAdaptiveMax.Opacity = p.AdaptiveDarkBoost ? 1.0 : 0.45;
            SliderDarkBoost.SetValueSilent(p.DarkAreaBoost);
            SliderDarkRange.SetValueSilent(p.DarkAreaRange);

            SliderTemperature.SetValueSilent(p.TemperatureKelvin);
            SliderHue.SetValueSilent(p.Hue);
            SliderTint.SetValueSilent(p.Tint);
            SliderBlueLight.SetValueSilent(p.BlueLightFilter);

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
            ChkScopeGameWindow.IsChecked = settings.ScopeGameColorToWindow;
            ChkGameOsd.IsChecked = settings.ShowGameOsdToast;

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
        GamesListPanel.Children.Clear();
        var rules = _controller.Settings.GameRules;
        GameCountBadge.Text = $"{rules.Count}";

        if (rules.Count == 0)
        {
            GamesListPanel.Children.Add(new TextBlock
            {
                Text = Loc.T("game_none_yet"),
                FontSize = 12,
                Foreground = (System.Windows.Media.Brush)FindResource("TextMuted"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 10, 2, 4)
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
                Padding = new Thickness(12, 9, 10, 9),
                Margin = new Thickness(0, 0, 0, 7)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Column 0: 32x32 Official Steam/Epic or High-Res .exe Icon
            var iconSrc = GameScannerService.GetGameIcon(captured);
            UIElement iconVisual = iconSrc is not null
                ? new Border
                {
                    Width = 34,
                    Height = 34,
                    CornerRadius = new CornerRadius(7),
                    ClipToBounds = true,
                    Background = (System.Windows.Media.Brush)FindResource("BgCard"),
                    Margin = new Thickness(0, 0, 12, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new System.Windows.Controls.Image { Source = iconSrc, Stretch = Stretch.UniformToFill }
                }
                : new Border
                {
                    Width = 34,
                    Height = 34,
                    CornerRadius = new CornerRadius(7),
                    Background = (System.Windows.Media.Brush)FindResource("BgCard"),
                    BorderBrush = (System.Windows.Media.Brush)FindResource("BorderSubtle"),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 12, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = captured.GameName.Length > 0 ? captured.GameName[..1].ToUpperInvariant() : "G",
                        FontSize = 13,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = (System.Windows.Media.Brush)FindResource("TextSecondary"),
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
            Grid.SetColumn(iconVisual, 0);

            // Column 1: Name + Source Pill + Profile Status
            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            var titleRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock
            {
                Text = captured.GameName,
                FontSize = 12.8,
                FontWeight = FontWeights.Medium,
                Foreground = (System.Windows.Media.Brush)FindResource("TextPrimary"),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (!string.IsNullOrWhiteSpace(captured.Source))
            {
                titleRow.Children.Add(new Border
                {
                    Background = (System.Windows.Media.Brush)FindResource("BgCard"),
                    BorderBrush = (System.Windows.Media.Brush)FindResource("BorderSubtle"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(6, 1, 6, 1),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = captured.Source,
                        FontSize = 9.5,
                        Foreground = (System.Windows.Media.Brush)FindResource("TextMuted")
                    }
                });
            }
            textStack.Children.Add(titleRow);

            string subText = hasConfig && captured.CustomProfile is not null
                ? $"{captured.ProcessName} · Vibrance {captured.CustomProfile.DigitalVibrance:0}% · Dark {captured.CustomProfile.DarkAreaBoost:0}% · γ {captured.CustomProfile.Gamma:0.00}"
                : $"{captured.ProcessName} · {Loc.T("game_not_configured")}";

            textStack.Children.Add(new TextBlock
            {
                Text = subText,
                FontSize = 10.5,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                Foreground = (System.Windows.Media.Brush)FindResource(hasConfig && captured.Enabled ? "AccentGreen" : "TextMuted"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(textStack, 1);

            // Column 2: Tune + Open File Location + Toggle + Remove
            var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var tuneBtn = new System.Windows.Controls.Button
            {
                Style = (Style)FindResource("PillButton"),
                Content = Loc.T("btn_tune"),
                Tag = hasConfig ? "Active" : null,
                Padding = new Thickness(11, 5, 11, 5),
                FontSize = 11.2,
                Margin = new Thickness(0, 0, 6, 0)
            };
            tuneBtn.Click += (_, _) =>
            {
                _controller.BeginEditGameCustomProfile(captured);
                SelectTab(0);
            };
            actions.Children.Add(tuneBtn);

            if (!string.IsNullOrWhiteSpace(captured.ExecutablePath) && File.Exists(captured.ExecutablePath))
            {
                var locBtn = new System.Windows.Controls.Button
                {
                    Style = (Style)FindResource("PillButton"),
                    Content = Loc.T("open_file_loc"),
                    ToolTip = captured.ExecutablePath,
                    Padding = new Thickness(9, 5, 9, 5),
                    FontSize = 10.8,
                    Margin = new Thickness(0, 0, 6, 0)
                };
                locBtn.Click += (_, _) => OpenGameFileLocation(captured.ExecutablePath);
                actions.Children.Add(locBtn);
            }

            if (hasConfig)
            {
                var enChk = new System.Windows.Controls.CheckBox
                {
                    Style = (Style)FindResource("MinimalToggle"),
                    IsChecked = captured.Enabled,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0)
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
                Width = 26,
                Height = 26,
                FontSize = 11,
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
            GamesListPanel.Children.Add(card);
        }
    }

    private void AdaptiveDarkToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents) return;
        bool on = ChkAdaptiveDark.IsChecked == true;
        _controller.Settings.Profile.AdaptiveDarkBoost = on;
        SliderAdaptiveMax.IsEnabled = on;
        SliderAdaptiveMax.Opacity = on ? 1.0 : 0.45;
        if (_controller.EditingGameRule is null)
            _controller.Settings.ActivePresetName = Loc.T("custom");
        _controller.ApplyAndScheduleSave();
        UpdateVisualPreviews();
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
        bool active = _controller.IsAnyVisualEffectActiveNow && !_isComparing;
        bool fullActive = _controller.ShouldEffectBeActiveNow && !_isComparing;
        double liveExtra = fullActive && p.AdaptiveDarkBoost ? _controller.LiveAdaptiveBoost : 0.0;

        var (r, g, b) = GammaRampBuilder.BuildNormalizedCurves(p, liveExtra);
        ToneCurve.UpdateCurves(r, g, b);
        CurveStatsBadge.Text = $"γ {p.Gamma:0.00}";
        SwatchesStatsBadge.Text = $"{p.DigitalVibrance:0}%";
        var previewProfile = _controller.IsDesktopFilterActiveNow
            ? new ColorProfile { FilterMode = p.FilterMode }
            : p;
        SwatchPreview.UpdatePreview(previewProfile, active);

        DotMatrix.Fill = (System.Windows.Media.Brush)FindResource(_controller.Engine.MagnificationReady && active ? "AccentGreen" : "TextMuted");
        DotLut.Fill = (System.Windows.Media.Brush)FindResource(_controller.Engine.LastLutApplied && fullActive ? "AccentGreen" : "TextMuted");

        if (p.AdaptiveDarkBoost && fullActive)
        {
            DotAdaptive.Fill = (System.Windows.Media.Brush)FindResource("AccentGreen");
            string val = liveExtra >= 1.0 ? $"+{liveExtra:0}%" : "0%";
            AdaptiveLiveBadge.Text = $"Auto {val}";
            AdaptiveRightVal.Text = val;
        }
        else
        {
            DotAdaptive.Fill = (System.Windows.Media.Brush)FindResource("TextMuted");
            AdaptiveLiveBadge.Text = "";
            AdaptiveRightVal.Text = Loc.T("bypass");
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
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 8),
                DataContext = capturedMode
            };
            btn.Click += (_, _) =>
            {
                _controller.Settings.Profile.FilterMode = capturedMode;
                if (capturedMode != ColorFilterMode.None)
                    _controller.Settings.IsEnabled = true;
                if (_controller.EditingGameRule is null)
                    _controller.Settings.ActivePresetName = Loc.T("custom");
                _controller.ApplyAndScheduleSave();
                SyncFromController();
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
            var targets = selectedIndex > 0
                ? new List<DisplayInfo> { displays[selectedIndex - 1] }
                : displays.ToList();
            QueryDdcAsync(targets);
        }
    }

    private void QueryDdcAsync(List<DisplayInfo> targets)
    {
        _ddcTargets = targets;
        if (targets.Count == 0)
        {
            DdcStatusText.Text = "—";
            DdcMiniLabel.Text = "—";
            DotDdc.Fill = (System.Windows.Media.Brush)FindResource("TextMuted");
            DdcSlidersPanel.IsEnabled = false;
            DdcSlidersPanel.Opacity = 0.45;
            return;
        }

        DdcStatusText.Text = Loc.T("ddc_query");
        _ = Task.Run(() =>
        {
            var supported = new List<(DisplayInfo Display, DdcCiCapabilities Caps)>();
            foreach (var d in targets)
            {
                var caps = _controller.Engine.QueryMonitorDdcCi(d);
                if (caps.Supported) supported.Add((d, caps));
            }
            return supported;
        }).ContinueWith(t =>
        {
            Dispatcher.Invoke(() =>
            {
                if (!ReferenceEquals(_ddcTargets, targets)) return;
                var supported = t.Result;
                if (supported.Count > 0)
                {
                    // Only write to monitors that actually responded to DDC/CI
                    _ddcTargets = supported.Select(x => x.Display).ToList();
                    var first = supported[0];

                    // Automatically capture original full VCP hardware backup on first encounter per monitor
                    foreach (var (disp, caps) in supported)
                        _controller.EnsureMonitorBackup(disp, caps);

                    ApplyDdcCapabilitiesToUi(first.Caps);

                    DdcSlidersPanel.IsEnabled = true;
                    DdcSlidersPanel.Opacity = 1.0;
                    string names = string.Join(", ", supported.Select(s => s.Display.FriendlyName));
                    DdcStatusText.Text = $"{Loc.T("ddc_connected")} ({names} · {first.Caps.Features.Count} VCP)";
                    DdcMiniLabel.Text = $"{first.Caps.Features.Count} VCP";
                    DotDdc.Fill = (System.Windows.Media.Brush)FindResource("AccentGreen");
                    UpdateDdcStagedUi();
                }
                else
                {
                    _ddcTargets = [];
                    _liveDdcVcp.Clear();
                    _stagedDdcVcp.Clear();
                    _ddcFeatureMeta.Clear();
                    DdcDynamicFeaturesPanel.Children.Clear();
                    DdcSlidersPanel.IsEnabled = false;
                    DdcSlidersPanel.Opacity = 0.45;
                    DdcStatusText.Text = Loc.T("ddc_unsupported");
                    DdcMiniLabel.Text = "—";
                    DdcBackupInfoText.Text = "";
                    DdcStagedBar.Visibility = Visibility.Collapsed;
                    DotDdc.Fill = (System.Windows.Media.Brush)FindResource("TextMuted");
                }
            });
        });
    }

    private void ApplyDdcCapabilitiesToUi(DdcCiCapabilities caps)
    {
        _liveDdcVcp.Clear();
        _stagedDdcVcp.Clear();
        _ddcFeatureMeta.Clear();
        DdcDynamicFeaturesPanel.Children.Clear();

        foreach (var f in caps.Features)
        {
            _liveDdcVcp[f.Code] = f.CurrentValue;
            _stagedDdcVcp[f.Code] = f.CurrentValue;
            _ddcFeatureMeta[f.Code] = f;
        }

        _liveDdcBrightness = caps.BrightnessCurrent;
        _liveDdcContrast = caps.ContrastCurrent;
        _stagedDdcBrightness = _liveDdcBrightness;
        _stagedDdcContrast = _liveDdcContrast;
        _ddcSupportsBrightness = caps.SupportsBrightness;
        _ddcSupportsContrast = caps.SupportsContrast;

        _suppressUiEvents = true;
        SliderDdcBrightness.Minimum = caps.BrightnessMin;
        SliderDdcBrightness.Maximum = caps.BrightnessMax;
        SliderDdcBrightness.DefaultValue = _liveDdcBrightness;
        SliderDdcBrightness.SetValueSilent(_liveDdcBrightness);
        SliderDdcBrightness.IsEnabled = _ddcSupportsBrightness;

        SliderDdcContrast.Minimum = caps.ContrastMin;
        SliderDdcContrast.Maximum = caps.ContrastMax;
        SliderDdcContrast.DefaultValue = _liveDdcContrast;
        SliderDdcContrast.SetValueSilent(_liveDdcContrast);
        SliderDdcContrast.IsEnabled = _ddcSupportsContrast;

        // Build dynamic controls ONLY for extra hardware VCP settings this monitor actually supports
        foreach (var feat in caps.Features)
        {
            if (feat.Code is DdcCiApi.VCP_BRIGHTNESS or DdcCiApi.VCP_CONTRAST)
                continue;

            var captured = feat;
            string label = GetVcpFeatureLabel(feat.Key);

            if (!feat.IsDiscrete)
            {
                var row = new ColorSliderRow
                {
                    Label = label,
                    Minimum = 0,
                    Maximum = feat.MaxValue,
                    DefaultValue = feat.CurrentValue,
                    TickStep = 1,
                    ValueFormatter = feat.MaxValue == 100
                        ? (v => $"{v:0}%")
                        : (v => $"{v:0}/{feat.MaxValue}")
                };

                if (feat.Code is DdcCiApi.VCP_RED_GAIN or DdcCiApi.VCP_RED_BLACK) row.ChannelAccent = (System.Windows.Media.Brush)FindResource("AccentRed");
                else if (feat.Code is DdcCiApi.VCP_GREEN_GAIN or DdcCiApi.VCP_GREEN_BLACK) row.ChannelAccent = (System.Windows.Media.Brush)FindResource("AccentGreen");
                else if (feat.Code is DdcCiApi.VCP_BLUE_GAIN or DdcCiApi.VCP_BLUE_BLACK) row.ChannelAccent = (System.Windows.Media.Brush)FindResource("AccentBlue");

                row.SetValueSilent(feat.CurrentValue);
                row.ValueChanged += v =>
                {
                    if (_suppressUiEvents) return;
                    _stagedDdcVcp[captured.Code] = (uint)Math.Round(v);
                    UpdateDdcStagedUi();
                };
                DdcDynamicFeaturesPanel.Children.Add(row);
            }
            else if (feat.AllowedValues.Count > 1)
            {
                var grid = new Grid { Margin = new Thickness(0, 4, 0, 8) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(175) });

                var lbl = new TextBlock
                {
                    Text = label,
                    FontSize = 12,
                    Foreground = (System.Windows.Media.Brush)FindResource("TextSecondary"),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 12, 0)
                };
                Grid.SetColumn(lbl, 0);

                var combo = new System.Windows.Controls.ComboBox
                {
                    Style = (Style)FindResource("DarkComboBox"),
                    VerticalAlignment = VerticalAlignment.Center
                };
                int selIdx = 0;
                for (int i = 0; i < feat.AllowedValues.Count; i++)
                {
                    uint val = feat.AllowedValues[i];
                    combo.Items.Add(new ComboBoxItem
                    {
                        Content = DdcCiApi.FormatDiscreteValueName(feat.Code, val),
                        Tag = val
                    });
                    if (val == feat.CurrentValue) selIdx = i;
                }
                combo.SelectedIndex = selIdx;
                combo.SelectionChanged += (_, _) =>
                {
                    if (_suppressUiEvents) return;
                    if (combo.SelectedItem is ComboBoxItem item && item.Tag is uint chosen)
                    {
                        _stagedDdcVcp[captured.Code] = chosen;
                        UpdateDdcStagedUi();
                    }
                };
                Grid.SetColumn(combo, 1);

                grid.Children.Add(lbl);
                grid.Children.Add(combo);
                DdcDynamicFeaturesPanel.Children.Add(grid);
            }
        }
        _suppressUiEvents = false;
    }

    private static string GetVcpFeatureLabel(string key) => key switch
    {
        "brightness" => Loc.T("sl_ddc_b"),
        "contrast" => Loc.T("sl_ddc_c"),
        "sharpness" => Loc.T("vcp_sharpness"),
        "red_gain" => Loc.T("vcp_red_gain"),
        "green_gain" => Loc.T("vcp_green_gain"),
        "blue_gain" => Loc.T("vcp_blue_gain"),
        "red_black" => Loc.T("vcp_red_black"),
        "green_black" => Loc.T("vcp_green_black"),
        "blue_black" => Loc.T("vcp_blue_black"),
        "saturation" => Loc.T("vcp_saturation"),
        "volume" => Loc.T("vcp_volume"),
        "color_preset" => Loc.T("vcp_color_preset"),
        "display_mode" => Loc.T("vcp_display_mode"),
        "input_source" => Loc.T("vcp_input_source"),
        _ => key
    };

    private Dictionary<byte, uint> GetPendingDdcChanges()
    {
        var diff = new Dictionary<byte, uint>();
        foreach (var (code, stagedVal) in _stagedDdcVcp)
        {
            if (!_liveDdcVcp.TryGetValue(code, out uint liveVal) || stagedVal != liveVal)
                diff[code] = stagedVal;
        }
        return diff;
    }

    private void UpdateDdcStagedUi(string? statusOverride = null)
    {
        if (DdcStagedBar is null || BtnDdcSaveApply is null) return;

        bool hasTargets = _ddcTargets.Count > 0;
        var diff = GetPendingDdcChanges();
        bool isDirty = hasTargets && diff.Count > 0;

        BtnDdcSaveApply.IsEnabled = isDirty && !_ddcBusy;
        BtnDdcCancel.Visibility = isDirty ? Visibility.Visible : Visibility.Collapsed;
        BtnDdcCancel.IsEnabled = !_ddcBusy;
        BtnDdcBackup.IsEnabled = hasTargets && !_ddcBusy;

        MonitorHardwareBackup? backup = hasTargets ? _controller.GetMonitorBackup(_ddcTargets[0]) : null;
        BtnDdcRestore.IsEnabled = backup is not null && !_ddcBusy;

        if (isDirty)
        {
            var parts = new List<string>();
            foreach (var (code, stagedVal) in diff)
            {
                uint liveVal = _liveDdcVcp.TryGetValue(code, out uint lv) ? lv : 0;
                string name = _ddcFeatureMeta.TryGetValue(code, out var meta) ? GetVcpFeatureLabel(meta.Key) : $"0x{code:X2}";
                string fromTxt = meta?.IsDiscrete == true ? DdcCiApi.FormatDiscreteValueName(code, liveVal) : $"{liveVal}";
                string toTxt = meta?.IsDiscrete == true ? DdcCiApi.FormatDiscreteValueName(code, stagedVal) : $"{stagedVal}";
                parts.Add($"{name}: {fromTxt} → {toTxt}");
            }
            DdcStagedText.Text = $"{string.Join("  ·  ", parts)}  ({Loc.T("ddc_staged_hint")})";
            DdcStagedBar.Visibility = Visibility.Visible;
        }
        else if (!string.IsNullOrWhiteSpace(statusOverride))
        {
            DdcStagedText.Text = statusOverride;
            DdcStagedBar.Visibility = Visibility.Visible;
        }
        else
        {
            DdcStagedBar.Visibility = Visibility.Collapsed;
        }

        if (backup is not null)
        {
            int count = Math.Max(2, backup.VcpValues.Count);
            DdcBackupInfoText.Text = $"{Loc.T("ddc_backup_info")} ({backup.DisplayName}): {Loc.T("sl_ddc_b")} {backup.Brightness}% · {Loc.T("sl_ddc_c")} {backup.Contrast}% · {count} VCP";
        }
        else
        {
            DdcBackupInfoText.Text = "";
        }
    }

    private void DdcSaveApply_Click(object sender, RoutedEventArgs e)
    {
        if (_ddcBusy || _ddcTargets.Count == 0) return;

        var diff = GetPendingDdcChanges();
        if (diff.Count == 0) return;

        var targets = _ddcTargets.ToList();
        _ddcBusy = true;
        UpdateDdcStagedUi();

        _ = Task.Run(() =>
        {
            foreach (var d in targets)
                _controller.Engine.ApplyMonitorVcpBatch(d, diff);

            Thread.Sleep(80);
            return _controller.Engine.QueryMonitorDdcCi(targets[0]);
        }).ContinueWith(t =>
        {
            Dispatcher.Invoke(() =>
            {
                _ddcBusy = false;
                var confirmed = t.Result;
                if (confirmed.Supported)
                    ApplyDdcCapabilitiesToUi(confirmed);

                UpdateDdcStagedUi($"✓ {Loc.T("ddc_applied_ok")} ({diff.Count} VCP · {_liveDdcBrightness}% / {_liveDdcContrast}%)");
            });
        });
    }

    private void DdcCancel_Click(object sender, RoutedEventArgs e)
    {
        if (_ddcTargets.Count == 0) return;
        // Rebuild controls cleanly from live cached state
        var caps = new DdcCiCapabilities(
            true, string.Empty, 0, _liveDdcBrightness, 100, 0, _liveDdcContrast, 100,
            _ddcSupportsBrightness, _ddcSupportsContrast,
            _ddcFeatureMeta.Values.Select(f => f with { CurrentValue = _liveDdcVcp.TryGetValue(f.Code, out uint lv) ? lv : f.CurrentValue }).ToList());
        ApplyDdcCapabilitiesToUi(caps);
        UpdateDdcStagedUi();
    }

    private void DdcSaveBackup_Click(object sender, RoutedEventArgs e)
    {
        if (_ddcTargets.Count == 0) return;
        foreach (var d in _ddcTargets)
            _controller.SaveMonitorBackup(d, _liveDdcVcp);
        UpdateDdcStagedUi($"✓ {Loc.T("ddc_backup_saved")} ({_liveDdcVcp.Count} VCP)");
    }

    private void DdcRestoreBackup_Click(object sender, RoutedEventArgs e)
    {
        if (_ddcBusy || _ddcTargets.Count == 0) return;
        var backup = _controller.GetMonitorBackup(_ddcTargets[0]);
        if (backup is null) return;

        var targets = _ddcTargets.ToList();
        _ddcBusy = true;
        UpdateDdcStagedUi();

        _ = Task.Run(() =>
        {
            foreach (var d in targets)
            {
                var b = _controller.GetMonitorBackup(d) ?? backup;
                var restoreBatch = new Dictionary<byte, uint>();
                if (b.VcpValues.Count > 0)
                {
                    foreach (var (hex, val) in b.VcpValues)
                    {
                        if (byte.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out byte code))
                        {
                            // Never randomly switch monitor Input Source during backup restore unless explicitly different
                            if (code == DdcCiApi.VCP_INPUT_SOURCE) continue;
                            restoreBatch[code] = val;
                        }
                    }
                }
                else
                {
                    if (_ddcSupportsBrightness) restoreBatch[DdcCiApi.VCP_BRIGHTNESS] = b.Brightness;
                    if (_ddcSupportsContrast) restoreBatch[DdcCiApi.VCP_CONTRAST] = b.Contrast;
                }

                _controller.Engine.ApplyMonitorVcpBatch(d, restoreBatch);
            }
            Thread.Sleep(80);
            return _controller.Engine.QueryMonitorDdcCi(targets[0]);
        }).ContinueWith(t =>
        {
            Dispatcher.Invoke(() =>
            {
                _ddcBusy = false;
                var confirmed = t.Result;
                if (confirmed.Supported)
                    ApplyDdcCapabilitiesToUi(confirmed);

                UpdateDdcStagedUi($"↺ {Loc.T("ddc_restored_ok")} ({_liveDdcBrightness}% / {_liveDdcContrast}%)");
            });
        });
    }

    private static void OpenGameFileLocation(string exePath)
    {
        try
        {
            if (File.Exists(exePath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{exePath}\"") { UseShellExecute = true });
            }
            else
            {
                string? dir = Path.GetDirectoryName(exePath);
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
            }
        }
        catch { }
    }

    private void OpenSettingsDir_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(SettingsStore.SettingsDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{SettingsStore.SettingsDirectory}\"") { UseShellExecute = true });
        }
        catch { }
    }

    private void UpdateDiagnostics()
    {
        var gpu = _controller.Engine.PrimaryGpu;
        DiagGpuText.Text = $"GPU: {gpu.Name} ({gpu.Vendor}" + (gpu.DedicatedVideoMemoryMb > 0 ? $" · {gpu.DedicatedVideoMemoryMb} MB VRAM)" : ")");
        DiagApisText.Text = $"API: DWM 5×5 GPU Matrix (0–300%) · GDI 16-bit LUT · Serialized DDC/CI · WinEvent Hook · {_controller.Engine.Displays.Count} Display(s)";

        using var proc = Process.GetCurrentProcess();
        double mb = proc.WorkingSet64 / (1024.0 * 1024.0);
        DiagMemText.Text = $"Working Set: {mb:0.0} MB · Tray: ~5 MB · Config: {SettingsStore.SettingsDirectory}";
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
            TabGames.IsChecked == true ? PanelGames :
            TabHotkeys.IsChecked == true ? PanelHotkeys :
            TabDisplay.IsChecked == true ? PanelDisplay :
            TabSystem.IsChecked == true ? PanelSystem :
            PanelColor;

        PanelColor.Visibility = ReferenceEquals(activePanel, PanelColor) ? Visibility.Visible : Visibility.Collapsed;
        PanelChannels.Visibility = ReferenceEquals(activePanel, PanelChannels) ? Visibility.Visible : Visibility.Collapsed;
        PanelGames.Visibility = ReferenceEquals(activePanel, PanelGames) ? Visibility.Visible : Visibility.Collapsed;
        PanelHotkeys.Visibility = ReferenceEquals(activePanel, PanelHotkeys) ? Visibility.Visible : Visibility.Collapsed;
        PanelDisplay.Visibility = ReferenceEquals(activePanel, PanelDisplay) ? Visibility.Visible : Visibility.Collapsed;
        PanelSystem.Visibility = ReferenceEquals(activePanel, PanelSystem) ? Visibility.Visible : Visibility.Collapsed;

        AnimatePanelEntrance(activePanel);

        if (TabSystem.IsChecked == true) UpdateDiagnostics();
        else if (TabHotkeys.IsChecked == true) RebuildHotkeysPanel();
        else if (TabGames.IsChecked == true) RebuildGamesPanel();
    }

    private static void AnimatePanelEntrance(UIElement element)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimation(0.4, 1.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease };
        var slide = new DoubleAnimation(5.0, 0.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease };

        var tt = element.RenderTransform as TranslateTransform ?? new TranslateTransform();
        element.RenderTransform = tt;
        element.BeginAnimation(OpacityProperty, fade);
        tt.BeginAnimation(TranslateTransform.YProperty, slide);
    }

    public void RebuildHotkeysPanel()
    {
        if (HotkeyModesPanel is null || HotkeyActionsPanel is null) return;
        CancelHotkeyCapture();

        HotkeyModesPanel.Children.Clear();
        HotkeyActionsPanel.Children.Clear();

        var s = _controller.Settings;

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

    private void PresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        if (PresetCombo.SelectedItem is ComboBoxItem item && item.Tag is NamedPreset preset)
        {
            _controller.ApplyPreset(preset);
            SyncFromController();
        }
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
            var targets = display is not null
                ? new List<DisplayInfo> { display }
                : _controller.Engine.Displays.ToList();
            QueryDdcAsync(targets);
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
        s.ScopeGameColorToWindow = ChkScopeGameWindow.IsChecked == true;
        s.ShowGameOsdToast = ChkGameOsd.IsChecked == true;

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

    private void DismissUpdateBanner_Click(object sender, RoutedEventArgs e) =>
        UpdateBanner.Visibility = Visibility.Collapsed;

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
