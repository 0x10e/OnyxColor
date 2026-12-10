using System.Windows.Interop;
using OnyxColor.Models;
using OnyxColor.Native;

namespace OnyxColor.Services;

/// <summary>
/// Hidden message-only window that dynamically registers user-customizable global hotkeys
/// for core actions and individual color modes / presets. Works even while minimized to tray.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private const int IdToggleActive = 0x5101;
    private const int IdReset = 0x5102;
    private const int IdCyclePreset = 0x5103;
    private const int IdVibranceUp = 0x5104;
    private const int IdVibranceDown = 0x5105;
    private const int IdPresetBase = 0x5200;

    private HwndSource? _hwndSource;
    private readonly List<int> _registeredIds = [];
    private readonly Dictionary<int, string> _presetIdMap = [];
    private bool _hookAttached;

    public event Action? ToggleRequested;
    public event Action? ResetRequested;
    public event Action? CyclePresetRequested;
    public event Action<double>? VibranceStepRequested;
    public event Action<string>? PresetHotkeyTriggered;

    public void ApplyBindings(AppSettings settings)
    {
        Disable();
        if (!settings.GlobalHotkeysEnabled) return;

        EnsureWindow();
        if (_hwndSource is null) return;

        RegisterOne(IdToggleActive, settings.HotkeyToggleActive, allowRepeat: false);
        RegisterOne(IdCyclePreset, settings.HotkeyCyclePreset, allowRepeat: false);
        RegisterOne(IdVibranceUp, settings.HotkeyVibranceUp, allowRepeat: true);
        RegisterOne(IdVibranceDown, settings.HotkeyVibranceDown, allowRepeat: true);
        RegisterOne(IdReset, settings.HotkeyReset, allowRepeat: false);

        int nextId = IdPresetBase;
        if (settings.PresetHotkeys is not null)
        {
            foreach (var kv in settings.PresetHotkeys)
            {
                if (kv.Value is null || !kv.Value.IsBound) continue;
                int id = nextId++;
                if (RegisterOne(id, kv.Value, allowRepeat: false))
                {
                    _presetIdMap[id] = kv.Key;
                }
            }
        }
    }

    public void Disable()
    {
        if (_hwndSource is not null)
        {
            foreach (int id in _registeredIds)
            {
                DwmAndWindowApi.UnregisterHotKey(_hwndSource.Handle, id);
            }
        }
        _registeredIds.Clear();
        _presetIdMap.Clear();
    }

    private void EnsureWindow()
    {
        if (_hwndSource is null)
        {
            var parameters = new HwndSourceParameters("OnyxColorHotkeySink")
            {
                Width = 0,
                Height = 0,
                ParentWindow = new IntPtr(-3) // HWND_MESSAGE
            };
            _hwndSource = new HwndSource(parameters);
        }

        if (!_hookAttached)
        {
            _hwndSource.AddHook(WndProc);
            _hookAttached = true;
        }
    }

    private bool RegisterOne(int id, HotkeyBinding? binding, bool allowRepeat)
    {
        if (_hwndSource is null || binding is null || !binding.IsBound)
            return false;

        uint mods = binding.Modifiers & (DwmAndWindowApi.MOD_ALT | DwmAndWindowApi.MOD_CONTROL | DwmAndWindowApi.MOD_SHIFT);
        if (!allowRepeat)
            mods |= DwmAndWindowApi.MOD_NOREPEAT;

        if (DwmAndWindowApi.RegisterHotKey(_hwndSource.Handle, id, mods, binding.VirtualKey))
        {
            _registeredIds.Add(id);
            return true;
        }
        return false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == DwmAndWindowApi.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (id == IdToggleActive)
            {
                ToggleRequested?.Invoke();
                handled = true;
            }
            else if (id == IdReset)
            {
                ResetRequested?.Invoke();
                handled = true;
            }
            else if (id == IdCyclePreset)
            {
                CyclePresetRequested?.Invoke();
                handled = true;
            }
            else if (id == IdVibranceUp)
            {
                VibranceStepRequested?.Invoke(+15.0);
                handled = true;
            }
            else if (id == IdVibranceDown)
            {
                VibranceStepRequested?.Invoke(-15.0);
                handled = true;
            }
            else if (_presetIdMap.TryGetValue(id, out var presetName))
            {
                PresetHotkeyTriggered?.Invoke(presetName);
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Disable();
        if (_hwndSource is not null && _hookAttached)
        {
            _hwndSource.RemoveHook(WndProc);
            _hookAttached = false;
        }
        _hwndSource?.Dispose();
        _hwndSource = null;
    }
}
