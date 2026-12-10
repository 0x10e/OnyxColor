using System.Windows.Interop;
using OnyxColor.Native;

namespace OnyxColor.Services;

/// <summary>
/// Hidden message-only window that handles global hotkeys even while the main UI is closed to tray.
/// Hotkeys:
///   Ctrl+Alt+V    -> Toggle Active / Bypass
///   Ctrl+Alt+R    -> Reset to Default
///   Ctrl+Alt+P    -> Cycle Presets live in-game
///   Ctrl+Alt+Up   -> Vibrance +15% (up to 300%)
///   Ctrl+Alt+Down -> Vibrance -15% (down to 0%)
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private const int HotkeyToggleId = 0x5101;
    private const int HotkeyResetId = 0x5102;
    private const int HotkeyCyclePresetId = 0x5103;
    private const int HotkeyVibranceUpId = 0x5104;
    private const int HotkeyVibranceDownId = 0x5105;

    private const uint VK_V = 0x56;
    private const uint VK_R = 0x52;
    private const uint VK_P = 0x50;
    private const uint VK_UP = 0x26;
    private const uint VK_DOWN = 0x28;

    private HwndSource? _hwndSource;
    private bool _registered;

    public event Action? ToggleRequested;
    public event Action? ResetRequested;
    public event Action? CyclePresetRequested;
    public event Action<double>? VibranceStepRequested;

    public bool Enable()
    {
        if (_registered) return true;

        var parameters = new HwndSourceParameters("OnyxColorHotkeySink")
        {
            Width = 0,
            Height = 0,
            ParentWindow = new IntPtr(-3) // HWND_MESSAGE
        };

        _hwndSource ??= new HwndSource(parameters);
        _hwndSource.AddHook(WndProc);

        uint mods = DwmAndWindowApi.MOD_CONTROL | DwmAndWindowApi.MOD_ALT | DwmAndWindowApi.MOD_NOREPEAT;
        uint modsRepeat = DwmAndWindowApi.MOD_CONTROL | DwmAndWindowApi.MOD_ALT;

        bool ok1 = DwmAndWindowApi.RegisterHotKey(_hwndSource.Handle, HotkeyToggleId, mods, VK_V);
        bool ok2 = DwmAndWindowApi.RegisterHotKey(_hwndSource.Handle, HotkeyResetId, mods, VK_R);
        bool ok3 = DwmAndWindowApi.RegisterHotKey(_hwndSource.Handle, HotkeyCyclePresetId, mods, VK_P);
        bool ok4 = DwmAndWindowApi.RegisterHotKey(_hwndSource.Handle, HotkeyVibranceUpId, modsRepeat, VK_UP);
        bool ok5 = DwmAndWindowApi.RegisterHotKey(_hwndSource.Handle, HotkeyVibranceDownId, modsRepeat, VK_DOWN);

        _registered = ok1 || ok2 || ok3 || ok4 || ok5;
        return _registered;
    }

    public void Disable()
    {
        if (_hwndSource is not null && _registered)
        {
            DwmAndWindowApi.UnregisterHotKey(_hwndSource.Handle, HotkeyToggleId);
            DwmAndWindowApi.UnregisterHotKey(_hwndSource.Handle, HotkeyResetId);
            DwmAndWindowApi.UnregisterHotKey(_hwndSource.Handle, HotkeyCyclePresetId);
            DwmAndWindowApi.UnregisterHotKey(_hwndSource.Handle, HotkeyVibranceUpId);
            DwmAndWindowApi.UnregisterHotKey(_hwndSource.Handle, HotkeyVibranceDownId);
            _hwndSource.RemoveHook(WndProc);
        }
        _registered = false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == DwmAndWindowApi.WM_HOTKEY)
        {
            switch (wParam.ToInt32())
            {
                case HotkeyToggleId:
                    ToggleRequested?.Invoke();
                    handled = true;
                    break;
                case HotkeyResetId:
                    ResetRequested?.Invoke();
                    handled = true;
                    break;
                case HotkeyCyclePresetId:
                    CyclePresetRequested?.Invoke();
                    handled = true;
                    break;
                case HotkeyVibranceUpId:
                    VibranceStepRequested?.Invoke(+15.0);
                    handled = true;
                    break;
                case HotkeyVibranceDownId:
                    VibranceStepRequested?.Invoke(-15.0);
                    handled = true;
                    break;
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Disable();
        _hwndSource?.Dispose();
        _hwndSource = null;
    }
}
