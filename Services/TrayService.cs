using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using OnyxColor.Models;
using OnyxColor.UI;

namespace OnyxColor.Services;

public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _activeIcon;
    private readonly Icon _bypassIcon;
    private TrayMenuWindow? _menuWindow;

    private bool _isActive = true;
    private bool _gameDetectEnabled = true;
    private bool _startWithWindows;
    private string _activeLabel = "Default";
    private string _gpuLabel = "Universal GPU";
    private List<NamedPreset> _presets = [];
    private List<GameProfileRule> _gameRules = [];

    public event Action? OpenWindowRequested;
    public event Action? ToggleActiveRequested;
    public event Action? ToggleGameDetectRequested;
    public event Action<GameProfileRule>? ToggleGameRuleRequested;
    public event Action<NamedPreset>? PresetSelected;
    public event Action? ResetRequested;
    public event Action? ToggleStartupRequested;
    public event Action? ExitRequested;

    public TrayService()
    {
        _activeIcon = CreateMinimalIcon(active: true);
        _bypassIcon = CreateMinimalIcon(active: false);

        _notifyIcon = new NotifyIcon
        {
            Icon = _activeIcon,
            Text = "OnyxColor",
            Visible = true
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                OpenWindowRequested?.Invoke();
            else if (e.Button == MouseButtons.Right)
                ShowCustomMenu();
        };
    }

    public void UpdateState(
        bool isActive,
        bool gameDetectEnabled,
        bool startWithWindows,
        string activePresetName,
        string gpuLabel,
        IEnumerable<NamedPreset> allPresets,
        IEnumerable<GameProfileRule> gameRules)
    {
        _isActive = isActive;
        _gameDetectEnabled = gameDetectEnabled;
        _startWithWindows = startWithWindows;
        _activeLabel = activePresetName;
        _gpuLabel = gpuLabel;
        _presets = allPresets.ToList();
        _gameRules = gameRules.ToList();

        _notifyIcon.Icon = isActive ? _activeIcon : _bypassIcon;
        string status = isActive ? activePresetName : Loc.T("bypass");
        string tooltip = $"OnyxColor — {status}";
        _notifyIcon.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;
    }

    private void ShowCustomMenu()
    {
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (_menuWindow is null)
            {
                _menuWindow = new TrayMenuWindow();
                _menuWindow.OpenWindowRequested += () => OpenWindowRequested?.Invoke();
                _menuWindow.ToggleActiveRequested += () => ToggleActiveRequested?.Invoke();
                _menuWindow.ToggleGameDetectRequested += () => ToggleGameDetectRequested?.Invoke();
                _menuWindow.ToggleGameRuleRequested += r => ToggleGameRuleRequested?.Invoke(r);
                _menuWindow.PresetSelected += p => PresetSelected?.Invoke(p);
                _menuWindow.ResetRequested += () => ResetRequested?.Invoke();
                _menuWindow.ToggleStartupRequested += () => ToggleStartupRequested?.Invoke();
                _menuWindow.ExitRequested += () => ExitRequested?.Invoke();
            }

            _menuWindow.ShowAtCursor(_isActive, _gameDetectEnabled, _startWithWindows, _activeLabel, _gpuLabel, _presets, _gameRules);
        });
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static Icon CreateMinimalIcon(bool active)
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new SolidBrush(Color.FromArgb(245, 11, 11, 16));
        g.FillEllipse(bgBrush, 1.5f, 1.5f, 29, 29);

        Color ringColor = active ? Color.FromArgb(245, 245, 250) : Color.FromArgb(110, 110, 124);
        using var ringPen = new Pen(ringColor, 2.2f);
        g.DrawEllipse(ringPen, 3.5f, 3.5f, 25, 25);

        if (active)
        {
            using var rBrush = new SolidBrush(Color.FromArgb(255, 248, 104, 104));
            using var gBrush = new SolidBrush(Color.FromArgb(255, 52, 218, 152));
            using var bBrush = new SolidBrush(Color.FromArgb(255, 88, 168, 255));
            g.FillEllipse(rBrush, 13.0f, 9.0f, 6.0f, 6.0f);
            g.FillEllipse(gBrush, 9.2f, 16.0f, 6.0f, 6.0f);
            g.FillEllipse(bBrush, 16.8f, 16.0f, 6.0f, 6.0f);
        }
        else
        {
            using var dimBrush = new SolidBrush(Color.FromArgb(115, 115, 128));
            g.FillEllipse(dimBrush, 12.5f, 12.5f, 7.0f, 7.0f);
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(hIcon).Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public void Dispose()
    {
        _menuWindow?.Close();
        _menuWindow = null;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _activeIcon.Dispose();
        _bypassIcon.Dispose();
    }
}
