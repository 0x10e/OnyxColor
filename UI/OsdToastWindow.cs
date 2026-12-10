using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace OnyxColor.UI;

/// <summary>
/// Minimal click-through, non-activating obsidian OSD pill for in-game profile & vibrance notifications.
/// Never steals keyboard/mouse focus from games.
/// </summary>
public sealed class OsdToastWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    private readonly TextBlock _titleBlock;
    private readonly TextBlock _detailBlock;
    private readonly Ellipse _statusDot;
    private readonly DispatcherTimer _hideTimer;

    public OsdToastWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        SizeToContent = SizeToContent.WidthAndHeight;

        _statusDot = new Ellipse
        {
            Width = 7,
            Height = 7,
            Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(52, 211, 153)),
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };

        _titleBlock = new TextBlock
        {
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(244, 244, 246)),
            VerticalAlignment = VerticalAlignment.Center
        };

        _detailBlock = new TextBlock
        {
            FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            FontSize = 11.5,
            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(154, 154, 168)),
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };

        var panel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        panel.Children.Add(_statusDot);
        panel.Children.Add(_titleBlock);
        panel.Children.Add(_detailBlock);

        Content = new Border
        {
            Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(238, 9, 9, 12)),
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(42, 42, 54)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(14, 9, 14, 9),
            Child = panel
        };

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        };

        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            Hide();
        };
    }

    public void ShowToast(string title, string detail, bool isActive = true)
    {
        _titleBlock.Text = title;
        _detailBlock.Text = detail;
        _statusDot.Fill = new SolidColorBrush(isActive
            ? System.Windows.Media.Color.FromRgb(52, 211, 153)
            : System.Windows.Media.Color.FromRgb(110, 110, 124));

        var workArea = SystemParameters.WorkArea;
        Show();
        UpdateLayout();
        Left = workArea.Right - ActualWidth - 20;
        Top = workArea.Top + 20;

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });

        _hideTimer.Stop();
        _hideTimer.Start();
    }
}
