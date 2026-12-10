using System.Windows.Threading;
using Microsoft.Win32;
using OnyxColor.Models;
using OnyxColor.Native;

namespace OnyxColor.Engine;

public sealed record EngineStatus(
    bool MagnificationReady,
    bool HardwareLutApplied,
    bool DwmMatrixApplied,
    GpuAdapterInfo PrimaryGpu,
    IReadOnlyList<DisplayInfo> Displays
);

/// <summary>
/// Coordinates DWM 5x5 GPU color matrix, per-monitor 16-bit hardware LUT, and DDC/CI.
/// While active, completely overrides GPU driver LUT/matrix curves; on bypass or exit,
/// faithfully restores the exact pre-launch GPU driver LUT and DWM matrix.
/// </summary>
public sealed class ColorEngine : IDisposable
{
    private readonly Action<Action> _invokeOnUi;
    private readonly WindowMagnifierOverlay? _windowOverlay;
    private readonly Dictionary<string, GammaRamp> _originalRamps = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sync = new();
    private List<DisplayInfo> _displays = [];
    private GpuAdapterInfo _primaryGpu;
    private MagColorEffect _originalMagEffect = MagColorEffect.Identity();
    private bool _hasOriginalMagEffect;
    private bool _magInitialized;
    private bool _disposed;

    private ColorProfile _lastProfile = new();
    private double _lastAdaptiveBoost;
    private bool _isEnabled = true;
    private bool _isComparingOriginal;
    private string? _targetDisplayDevice;
    private IntPtr _scopedWindowHwnd;

    public event Action? DisplaysChanged;

    public bool MagnificationReady => _magInitialized;
    public bool LastMatrixApplied { get; private set; }
    public bool LastLutApplied { get; private set; }
    public bool IsWindowScopedActive => _windowOverlay?.IsActive == true;
    public GpuAdapterInfo PrimaryGpu => _primaryGpu;
    public IReadOnlyList<DisplayInfo> Displays => _displays;

    public ColorEngine(Action<Action>? invokeOnUi = null, Dispatcher? uiDispatcher = null)
    {
        _invokeOnUi = invokeOnUi ?? (action => action());
        _windowOverlay = uiDispatcher is not null ? new WindowMagnifierOverlay(uiDispatcher) : null;
        _primaryGpu = DxgiApi.GetPrimaryGpu();
        RefreshDisplays(captureOriginalRamps: true);

        try
        {
            _magInitialized = MagnificationApi.MagInitialize();
            if (_magInitialized)
            {
                _hasOriginalMagEffect = MagnificationApi.MagGetFullscreenColorEffect(out _originalMagEffect);
            }
        }
        catch
        {
            _magInitialized = false;
        }

        SystemEvents.DisplaySettingsChanged += OnSystemDisplayChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    public EngineStatus GetStatus() => new(
        _magInitialized,
        LastLutApplied,
        LastMatrixApplied,
        _primaryGpu,
        _displays
    );

    public void RefreshDisplays(bool captureOriginalRamps = false)
    {
        lock (_sync)
        {
            _displays = DisplayDiscoveryApi.EnumerateDisplays();
            if (captureOriginalRamps)
            {
                foreach (var d in _displays)
                {
                    if (!_originalRamps.ContainsKey(d.DeviceName) && GammaRampApi.TryGetGammaRamp(d.DeviceName, out var ramp))
                    {
                        _originalRamps[d.DeviceName] = ramp;
                    }
                }
            }
        }
    }

    public void Apply(
        ColorProfile profile,
        bool enabled,
        string? targetDisplayDevice = null,
        bool comparingOriginal = false,
        double adaptiveExtraBoost = 0.0,
        IntPtr scopedWindowHwnd = default)
    {
        lock (_sync)
        {
            if (_disposed) return;

            _lastProfile = profile.Clone();
            _lastAdaptiveBoost = adaptiveExtraBoost;
            _isEnabled = enabled;
            _targetDisplayDevice = targetDisplayDevice;
            _isComparingOriginal = comparingOriginal;
            _scopedWindowHwnd = scopedWindowHwnd;

            bool shouldApply = enabled && !comparingOriginal;
            string? effectiveLutDevice = targetDisplayDevice;

            // 1. DWM 5x5 Color Matrix (NVIDIA / AMD / Intel via Magnification.dll)
            if (_magInitialized)
            {
                if (shouldApply && scopedWindowHwnd != IntPtr.Zero && _windowOverlay is not null)
                {
                    var matrix = ColorMatrixBuilder.Build(profile);
                    var restoreMat = _hasOriginalMagEffect ? _originalMagEffect : MagColorEffect.Identity();
                    MagnificationApi.MagSetFullscreenColorEffect(ref restoreMat);

                    bool scopedOk = _windowOverlay.ApplyToWindow(scopedWindowHwnd, matrix);
                    if (scopedOk)
                    {
                        LastMatrixApplied = true;
                        effectiveLutDevice = DisplayDiscoveryApi.GetDeviceNameForWindow(scopedWindowHwnd) ?? targetDisplayDevice;
                    }
                    else
                    {
                        LastMatrixApplied = MagnificationApi.MagSetFullscreenColorEffect(ref matrix);
                    }
                }
                else if (shouldApply && !string.IsNullOrEmpty(targetDisplayDevice) && _windowOverlay is not null)
                {
                    // True per-monitor 5x5 color matrix scoping: affects ONLY the selected monitor, leaving other monitors untouched!
                    var selectedDisplay = _displays.FirstOrDefault(d =>
                        string.Equals(d.DeviceName, targetDisplayDevice, StringComparison.OrdinalIgnoreCase));
                    var matrix = ColorMatrixBuilder.Build(profile);

                    if (selectedDisplay is not null && _displays.Count > 1)
                    {
                        var restoreMat = _hasOriginalMagEffect ? _originalMagEffect : MagColorEffect.Identity();
                        MagnificationApi.MagSetFullscreenColorEffect(ref restoreMat);

                        if (_windowOverlay.ApplyToMonitorRect(selectedDisplay.Bounds, matrix))
                            LastMatrixApplied = true;
                        else
                            LastMatrixApplied = MagnificationApi.MagSetFullscreenColorEffect(ref matrix);
                    }
                    else
                    {
                        _windowOverlay.Hide();
                        LastMatrixApplied = MagnificationApi.MagSetFullscreenColorEffect(ref matrix);
                    }
                }
                else
                {
                    _windowOverlay?.Hide();
                    var matrix = shouldApply
                        ? ColorMatrixBuilder.Build(profile)
                        : (_hasOriginalMagEffect ? _originalMagEffect : MagColorEffect.Identity());
                    LastMatrixApplied = MagnificationApi.MagSetFullscreenColorEffect(ref matrix);
                }
            }
            else
            {
                _windowOverlay?.Hide();
                LastMatrixApplied = false;
            }

            // 2. Per-Monitor 16-bit Hardware Gamma LUT (gdi32.dll SetDeviceGammaRamp)
            ApplyLutInternal(profile, shouldApply, effectiveLutDevice, adaptiveExtraBoost);
        }
    }

    /// <summary>
    /// Fast path for real-time Adaptive Dark-Scene Brightening: updates only the 16-bit hardware LUT
    /// without touching the DWM color matrix.
    /// </summary>
    public void UpdateAdaptiveLut(double adaptiveExtraBoost)
    {
        lock (_sync)
        {
            if (_disposed) return;
            _lastAdaptiveBoost = adaptiveExtraBoost;
            bool shouldApply = _isEnabled && !_isComparingOriginal;
            if (!shouldApply) return;
            string? effectiveDevice = _scopedWindowHwnd != IntPtr.Zero
                ? (DisplayDiscoveryApi.GetDeviceNameForWindow(_scopedWindowHwnd) ?? _targetDisplayDevice)
                : _targetDisplayDevice;
            ApplyLutInternal(_lastProfile, true, effectiveDevice, adaptiveExtraBoost);
        }
    }

    private void ApplyLutInternal(ColorProfile profile, bool shouldApply, string? targetDisplayDevice, double adaptiveExtraBoost)
    {
        bool anyLutOk = false;
        GammaRamp? activeRamp = shouldApply ? GammaRampBuilder.Build(profile, adaptiveExtraBoost) : null;

        foreach (var display in _displays)
        {
            bool isSelected = string.IsNullOrEmpty(targetDisplayDevice)
                || string.Equals(display.DeviceName, targetDisplayDevice, StringComparison.OrdinalIgnoreCase);

            if (shouldApply && isSelected && activeRamp.HasValue)
            {
                if (GammaRampApi.TrySetGammaRamp(display.DeviceName, activeRamp.Value))
                    anyLutOk = true;
            }
            else
            {
                var restore = _originalRamps.TryGetValue(display.DeviceName, out var orig)
                    ? orig
                    : GammaRamp.Identity();
                if (GammaRampApi.TrySetGammaRamp(display.DeviceName, restore))
                    anyLutOk = true;
            }
        }

        LastLutApplied = anyLutOk;
    }

    public void ReapplyCurrent()
    {
        Apply(_lastProfile, _isEnabled, _targetDisplayDevice, _isComparingOriginal, _lastAdaptiveBoost, _scopedWindowHwnd);
    }

    public void RestoreSystemDefaults()
    {
        lock (_sync)
        {
            _windowOverlay?.Hide();
            if (_magInitialized)
            {
                var restoreMat = _hasOriginalMagEffect ? _originalMagEffect : MagColorEffect.Identity();
                MagnificationApi.MagSetFullscreenColorEffect(ref restoreMat);
            }

            foreach (var display in _displays)
            {
                var restore = _originalRamps.TryGetValue(display.DeviceName, out var orig)
                    ? orig
                    : GammaRamp.Identity();
                GammaRampApi.TrySetGammaRamp(display.DeviceName, restore);
            }
        }
    }

    public DdcCiCapabilities QueryMonitorDdcCi(DisplayInfo display) =>
        DdcCiApi.QueryCapabilities(display.HMonitor);

    public bool SetMonitorHardwareBrightness(DisplayInfo display, uint value) =>
        DdcCiApi.TrySetBrightness(display.HMonitor, value);

    public bool SetMonitorHardwareContrast(DisplayInfo display, uint value) =>
        DdcCiApi.TrySetContrast(display.HMonitor, value);

    public (bool BrightnessOk, bool ContrastOk) ApplyMonitorHardwareSettings(DisplayInfo display, uint? brightness, uint? contrast) =>
        DdcCiApi.TryApplySettings(display.HMonitor, brightness, contrast);

    public bool ResetMonitorFactoryPicture(DisplayInfo display) =>
        DdcCiApi.TryResetMonitorFactoryPicture(display.HMonitor);

    private void OnSystemDisplayChanged(object? sender, EventArgs e)
    {
        _invokeOnUi(() =>
        {
            if (_disposed) return;
            RefreshDisplays(captureOriginalRamps: true);
            ReapplyCurrent();
            DisplaysChanged?.Invoke();
        });
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            _ = Task.Delay(1200).ContinueWith(_ =>
            {
                _invokeOnUi(() =>
                {
                    if (_disposed) return;
                    try { ReapplyCurrent(); } catch { }
                });
            });
        }
    }

    public void Dispose() => Dispose(restoreDefaults: true);

    public void Dispose(bool restoreDefaults)
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;

            SystemEvents.DisplaySettingsChanged -= OnSystemDisplayChanged;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            _windowOverlay?.Dispose();

            if (restoreDefaults)
            {
                if (_magInitialized)
                {
                    var restoreMat = _hasOriginalMagEffect ? _originalMagEffect : MagColorEffect.Identity();
                    MagnificationApi.MagSetFullscreenColorEffect(ref restoreMat);
                }

                foreach (var display in _displays)
                {
                    var restore = _originalRamps.TryGetValue(display.DeviceName, out var orig)
                        ? orig
                        : GammaRamp.Identity();
                    GammaRampApi.TrySetGammaRamp(display.DeviceName, restore);
                }
            }

            if (_magInitialized)
            {
                try { MagnificationApi.MagUninitialize(); } catch { }
                _magInitialized = false;
            }
        }
    }
}
