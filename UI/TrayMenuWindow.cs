using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using OnyxColor.Models;
using OnyxColor.Services;

namespace OnyxColor.UI;

/// <summary>
/// Custom pure-black minimalist WPF popup menu for the Windows taskbar system tray.
/// Displays active status, auto game detection toggle, configured games with real .exe icons, and quick presets.
/// </summary>
public sealed class TrayMenuWindow : Window
{
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    public event Action? OpenWindowRequested;
    public event Action? ToggleActiveRequested;
    public event Action? ToggleGameDetectRequested;
    public event Action<GameProfileRule>? ToggleGameRuleRequested;
    public event Action<NamedPreset>? PresetSelected;
    public event Action? ResetRequested;
    public event Action? ToggleStartupRequested;
    public event Action? ExitRequested;

    private readonly StackPanel _rootStack;

    public TrayMenuWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI");

        _rootStack = new StackPanel { Width = 264 };

        Content = new Border
        {
            Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(10, 10, 14)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(40, 40, 52)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(8),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 22,
                ShadowDepth = 6,
                Opacity = 0.65,
                Color = Colors.Black
            },
            Child = _rootStack
        };

        Deactivated += (_, _) => HideSafe();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) HideSafe(); };
    }

    public void ShowAtCursor(
        bool isActive,
        bool gameDetectEnabled,
        bool startWithWindows,
        string activePresetLabel,
        string gpuLabel,
        IReadOnlyList<NamedPreset> presets,
        IReadOnlyList<GameProfileRule> gameRules)
    {
        RebuildContent(isActive, gameDetectEnabled, startWithWindows, activePresetLabel, gpuLabel, presets, gameRules);

        Show();
        UpdateLayout();

        GetCursorPos(out var pt);
        var source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        double dipX = pt.X / dpiX;
        double dipY = pt.Y / dpiY;

        var work = SystemParameters.WorkArea;
        double targetLeft = dipX - ActualWidth + 18;
        double targetTop = dipY - ActualHeight - 10;

        if (targetLeft + ActualWidth > work.Right - 8) targetLeft = work.Right - ActualWidth - 8;
        if (targetLeft < work.Left + 8) targetLeft = work.Left + 8;
        if (targetTop < work.Top + 8) targetTop = dipY + 10;
        if (targetTop + ActualHeight > work.Bottom - 8) targetTop = work.Bottom - ActualHeight - 8;

        Left = targetLeft;
        Top = targetTop;
        Activate();

        // Subtle calm-sharp reveal
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease });
    }

    private void RebuildContent(
        bool isActive,
        bool gameDetectEnabled,
        bool startWithWindows,
        string activePresetLabel,
        string gpuLabel,
        IReadOnlyList<NamedPreset> presets,
        IReadOnlyList<GameProfileRule> gameRules)
    {
        _rootStack.Children.Clear();

        // Brand Header
        var headerGrid = new Grid { Margin = new Thickness(6, 4, 6, 8) };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var brandStack = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        var titleRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        titleRow.Children.Add(new TextBlock
        {
            Text = "ONYX",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = BrushOf(244, 244, 246)
        });
        titleRow.Children.Add(new TextBlock
        {
            Text = " COLOR",
            FontSize = 12,
            FontWeight = FontWeights.Light,
            Foreground = BrushOf(105, 105, 120)
        });
        brandStack.Children.Add(titleRow);
        brandStack.Children.Add(new TextBlock
        {
            Text = gpuLabel,
            FontSize = 10,
            Foreground = BrushOf(125, 125, 140),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        Grid.SetColumn(brandStack, 0);

        var statusPill = new Border
        {
            Background = isActive ? BrushOf(20, 38, 29) : BrushOf(26, 26, 34),
            BorderBrush = isActive ? BrushOf(38, 80, 58) : BrushOf(44, 44, 56),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(7, 3, 7, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = isActive ? Loc.T("active") : Loc.T("bypass"),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = isActive ? BrushOf(52, 211, 153) : BrushOf(140, 140, 155)
            }
        };
        Grid.SetColumn(statusPill, 1);

        headerGrid.Children.Add(brandStack);
        headerGrid.Children.Add(statusPill);
        _rootStack.Children.Add(headerGrid);

        // Primary Actions
        _rootStack.Children.Add(CreateMenuButton(Loc.T("tray_open"), null, isBold: true, onClick: () =>
        {
            HideSafe();
            OpenWindowRequested?.Invoke();
        }));

        _rootStack.Children.Add(CreateToggleButton(Loc.T("tray_active"), isActive, onClick: () =>
        {
            HideSafe();
            ToggleActiveRequested?.Invoke();
        }));

        _rootStack.Children.Add(CreateToggleButton(Loc.T("tray_game_detect"), gameDetectEnabled, onClick: () =>
        {
            HideSafe();
            ToggleGameDetectRequested?.Invoke();
        }));

        // Configured Games with Real .exe Icons (only games user actually configured)
        var configuredGames = gameRules.Where(g => g.CustomProfile is not null).Take(5).ToList();
        if (configuredGames.Count > 0)
        {
            _rootStack.Children.Add(CreateDivider());
            _rootStack.Children.Add(new TextBlock
            {
                Text = Loc.T("tray_games"),
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushOf(105, 105, 120),
                Margin = new Thickness(8, 2, 8, 5)
            });

            foreach (var game in configuredGames)
            {
                var captured = game;
                _rootStack.Children.Add(CreateGameRow(captured, () =>
                {
                    HideSafe();
                    ToggleGameRuleRequested?.Invoke(captured);
                }));
            }
        }

        _rootStack.Children.Add(CreateDivider());

        // Quick Presets
        _rootStack.Children.Add(new TextBlock
        {
            Text = Loc.T("tray_presets"),
            FontSize = 9.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = BrushOf(105, 105, 120),
            Margin = new Thickness(8, 2, 8, 5)
        });

        var presetScroll = new ScrollViewer
        {
            MaxHeight = 160,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        var presetList = new StackPanel();
        foreach (var preset in presets)
        {
            var captured = preset;
            bool selected = string.Equals(activePresetLabel, captured.Name, StringComparison.OrdinalIgnoreCase);
            presetList.Children.Add(CreatePresetRow(captured.Name, $"{captured.Profile.DigitalVibrance:0}%", selected, () =>
            {
                HideSafe();
                PresetSelected?.Invoke(captured);
            }));
        }
        presetScroll.Content = presetList;
        _rootStack.Children.Add(presetScroll);

        _rootStack.Children.Add(CreateDivider());

        _rootStack.Children.Add(CreateMenuButton(Loc.T("tray_reset"), "Ctrl+Alt+R", isBold: false, onClick: () =>
        {
            HideSafe();
            ResetRequested?.Invoke();
        }));

        _rootStack.Children.Add(CreateToggleButton(Loc.T("tray_startup"), startWithWindows, onClick: () =>
        {
            HideSafe();
            ToggleStartupRequested?.Invoke();
        }));

        _rootStack.Children.Add(CreateDivider());

        _rootStack.Children.Add(CreateMenuButton(Loc.T("tray_exit"), null, isBold: false, isDanger: true, onClick: () =>
        {
            HideSafe();
            ExitRequested?.Invoke();
        }));
    }

    private UIElement CreateGameRow(GameProfileRule rule, Action onClick)
    {
        var border = new Border
        {
            Background = System.Windows.Media.Brushes.Transparent,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 5, 8, 5),
            Margin = new Thickness(0, 0, 0, 2),
            Cursor = System.Windows.Input.Cursors.Hand
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var iconSrc = GameScannerService.GetGameIcon(rule.ExecutablePath);
        UIElement iconEl = iconSrc is not null
            ? new System.Windows.Controls.Image { Source = iconSrc, Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }
            : new Border
            {
                Width = 16, Height = 16, CornerRadius = new CornerRadius(4),
                Background = BrushOf(28, 28, 38), Margin = new Thickness(0, 0, 8, 0),
                Child = new TextBlock { Text = rule.GameName.Length > 0 ? rule.GameName[..1].ToUpperInvariant() : "G", FontSize = 9, Foreground = BrushOf(180, 180, 196), HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
        Grid.SetColumn(iconEl, 0);

        var lbl = new TextBlock
        {
            Text = rule.GameName,
            FontSize = 11.5,
            Foreground = rule.Enabled ? BrushOf(240, 240, 246) : BrushOf(130, 130, 144),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        Grid.SetColumn(lbl, 1);

        var badge = new TextBlock
        {
            Text = rule.Enabled && rule.CustomProfile is not null ? $"{rule.CustomProfile.DigitalVibrance:0}%" : Loc.T("bypass"),
            FontSize = 10,
            FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            Foreground = rule.Enabled ? BrushOf(52, 211, 153) : BrushOf(95, 95, 110),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(badge, 2);

        grid.Children.Add(iconEl);
        grid.Children.Add(lbl);
        grid.Children.Add(badge);

        border.Child = grid;
        border.MouseEnter += (_, _) => border.Background = BrushOf(28, 28, 38);
        border.MouseLeave += (_, _) => border.Background = System.Windows.Media.Brushes.Transparent;
        border.MouseLeftButtonUp += (_, _) => onClick();
        return border;
    }

    private UIElement CreateMenuButton(string text, string? hint, bool isBold, Action onClick, bool isDanger = false)
    {
        var border = new Border
        {
            Background = System.Windows.Media.Brushes.Transparent,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(9, 7, 9, 7),
            Cursor = System.Windows.Input.Cursors.Hand
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var lbl = new TextBlock
        {
            Text = text,
            FontSize = 12,
            FontWeight = isBold ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = isDanger ? BrushOf(248, 113, 113) : BrushOf(240, 240, 246),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(lbl, 0);
        grid.Children.Add(lbl);

        if (!string.IsNullOrEmpty(hint))
        {
            var hintBlock = new TextBlock
            {
                Text = hint,
                FontSize = 10,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                Foreground = BrushOf(100, 100, 116),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(hintBlock, 1);
            grid.Children.Add(hintBlock);
        }

        border.Child = grid;
        border.MouseEnter += (_, _) => border.Background = isDanger ? BrushOf(44, 20, 24) : BrushOf(26, 26, 35);
        border.MouseLeave += (_, _) => border.Background = System.Windows.Media.Brushes.Transparent;
        border.MouseLeftButtonUp += (_, _) => onClick();
        return border;
    }

    private UIElement CreateToggleButton(string text, bool isOn, Action onClick)
    {
        var border = new Border
        {
            Background = System.Windows.Media.Brushes.Transparent,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(9, 7, 9, 7),
            Cursor = System.Windows.Input.Cursors.Hand
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 12,
            Foreground = BrushOf(232, 232, 240),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        var pill = new Border
        {
            Width = 28,
            Height = 15,
            CornerRadius = new CornerRadius(7.5),
            Background = isOn ? BrushOf(242, 242, 246) : BrushOf(34, 34, 44),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Ellipse
            {
                Width = 11,
                Height = 11,
                Fill = isOn ? BrushOf(9, 9, 12) : BrushOf(128, 128, 142),
                HorizontalAlignment = isOn ? System.Windows.HorizontalAlignment.Right : System.Windows.HorizontalAlignment.Left,
                Margin = isOn ? new Thickness(0, 0, 2, 0) : new Thickness(2, 0, 0, 0)
            }
        };
        Grid.SetColumn(pill, 1);
        grid.Children.Add(pill);

        border.Child = grid;
        border.MouseEnter += (_, _) => border.Background = BrushOf(26, 26, 35);
        border.MouseLeave += (_, _) => border.Background = System.Windows.Media.Brushes.Transparent;
        border.MouseLeftButtonUp += (_, _) => onClick();
        return border;
    }

    private UIElement CreatePresetRow(string name, string vibBadge, bool selected, Action onClick)
    {
        var border = new Border
        {
            Background = selected ? BrushOf(26, 26, 36) : System.Windows.Media.Brushes.Transparent,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(9, 5.5, 9, 5.5),
            Margin = new Thickness(0, 0, 0, 2),
            Cursor = System.Windows.Input.Cursors.Hand
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var dot = new Ellipse
        {
            Width = 6,
            Height = 6,
            Fill = selected ? BrushOf(52, 211, 153) : BrushOf(55, 55, 70),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(dot, 0);

        var lbl = new TextBlock
        {
            Text = name,
            FontSize = 11.5,
            FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = selected ? BrushOf(246, 246, 250) : BrushOf(205, 205, 218),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(lbl, 1);

        var badge = new TextBlock
        {
            Text = vibBadge,
            FontSize = 10,
            FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            Foreground = BrushOf(115, 115, 130),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(badge, 2);

        grid.Children.Add(dot);
        grid.Children.Add(lbl);
        grid.Children.Add(badge);

        border.Child = grid;
        border.MouseEnter += (_, _) => border.Background = BrushOf(34, 34, 46);
        border.MouseLeave += (_, _) => border.Background = selected ? BrushOf(26, 26, 36) : System.Windows.Media.Brushes.Transparent;
        border.MouseLeftButtonUp += (_, _) => onClick();
        return border;
    }

    private static UIElement CreateDivider() => new Border
    {
        Height = 1,
        Background = BrushOf(30, 30, 40),
        Margin = new Thickness(4, 5, 4, 5)
    };

    private static SolidColorBrush BrushOf(byte r, byte g, byte b)
    {
        var br = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
        br.Freeze();
        return br;
    }

    private void HideSafe()
    {
        if (IsVisible) Hide();
    }
}
