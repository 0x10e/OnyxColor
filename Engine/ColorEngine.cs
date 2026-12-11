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
/// Zero-FPS-loss display color engine coordinating:
/// 1. Per-monitor GPU hardware display color (AMD ADL / NVIDIA NVAPI — 0% GPU/CPU, native 180Hz/360Hz, Exclusive Fullscreen)
/// 2. Native DWM 5x5 GPU color matrix (MagSetFullscreenColorEffect — only for residual/extended >200% vibrance & filters, 0 overlay windows)
/// 3. Per-monitor 16-bit hardware gamma LUT (SetDeviceGammaRamp) and physical DDC/CI monitor control.
/// Faithfully captures and restores exact pre-launch GPU driver color & LUT state on bypass or exit.
/// </summary>
public sealed class ColorEngine : IDisposable
{
    private readonly Action<Action> _invokeOnUi;
    private readonly HardwareDisplayColorApi _hwDisplayColor = new();
    private readonly Dictionary<string, GammaRamp> _originalRamps = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sync = new();
    private List<DisplayInfo> _displays = [];
    private GpuAdapterInfo _primaryGpu;
    private MagColorEffect _originalMagEffect = MagColorEffect.Identity();
    private bool _hasOriginalMagEffect;
    private bool _magInitialized;
    private bool _dwmMatrixOverridden;
    private bool _disposed;

    private ColorProfile _lastProfile = new();
    private double _lastAdaptiveBoost;
    private bool _isEnabled = true;
    private bool _isComparingOriginal;
    private string? _targetDisplayDevice;
    private IntPtr _scopedWindowHwnd;

    public event Action? DisplaysChanged;

    public bool MagnificationReady => _magInitialized;
    public bool HardwareColorReady => _hwDisplayColor.IsAvailable;
    public string HardwareColorBackend => _hwDisplayColor.BackendName;
    public bool LastHardwareColorApplied { get; private set; }
    public bool LastMatrixApplied { get; private set; }
    public bool LastLutApplied { get; private set; }
    public GpuAdapterInfo PrimaryGpu => _primaryGpu;
    public IReadOnlyList<DisplayInfo> Displays => _displays;

    public ColorEngine(Action<Action>? invokeOnUi = null)
    {
        _invokeOnUi = invokeOnUi ?? (action => action());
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
        _magInitialized || _hwDisplayColor.IsAvailable,
        LastLutApplied,
        LastMatrixApplied || LastHardwareColorApplied,
        _primaryGpu,
        _displays
    );

    public void RefreshDisplays(bool captureOriginalRamps = false)
    {
        lock (_sync)
        {
            _displays = DisplayDiscoveryApi.EnumerateDisplays();
            _hwDisplayColor.RefreshDisplays();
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
            string? effectiveDevice = scopedWindowHwnd != IntPtr.Zero
                ? (DisplayDiscoveryApi.GetDeviceNameForWindow(scopedWindowHwnd) ?? targetDisplayDevice)
                : targetDisplayDevice;

            // 1. Per-Monitor GPU Hardware Display Color (AMD ADL / NVIDIA NVAPI — 0 FPS drop, native refresh rate)
            bool anyHwApplied = false;
            ColorProfile? firstResidual = null;
            int selectedCount = 0;
            int hwHandledCount = 0;

            if (shouldApply && _hwDisplayColor.IsAvailable)
            {
                foreach (var display in _displays)
                {
                    bool isSelected = string.IsNullOrEmpty(effectiveDevice)
                        || string.Equals(display.DeviceName, effectiveDevice, StringComparison.OrdinalIgnoreCase);

                    if (isSelected)
                    {
                        selectedCount++;
                        if (_hwDisplayColor.SupportsDevice(display.DeviceName))
                        {
                            var res = _hwDisplayColor.ApplyToDisplay(display.DeviceName, profile, out bool handled);
                            if (handled)
                            {
                                anyHwApplied = true;
                                hwHandledCount++;
                                firstResidual ??= res;
                            }
                        }
                    }
                    else
                    {
                        _hwDisplayColor.RestoreDisplay(display.DeviceName);
                    }
                }
            }
            else
            {
                _hwDisplayColor.RestoreAll();
            }

            LastHardwareColorApplied = anyHwApplied;

            // 2. Native DWM 5x5 GPU Color Matrix (MagSetFullscreenColorEffect — native 180Hz/360Hz, zero overlay windows).
            //    Only engaged when residual adjustments exceed hardware per-monitor range (>200% vibrance, filters, tint, etc.).
            //    When the residual matrix is identity, DWM is left completely untouched (0 overhead, secondary monitors untouched).
            if (_magInitialized)
            {
                bool allSelectedHandledByHw = selectedCount > 0 && hwHandledCount == selectedCount && firstResidual is not null;
                var matrixSource = allSelectedHandledByHw ? firstResidual! : profile;

                if (shouldApply)
                {
                    var matrix = ColorMatrixBuilder.Build(matrixSource);
                    if (!matrix.IsApproximatelyIdentity())
                    {
                        LastMatrixApplied = MagnificationApi.MagSetFullscreenColorEffect(ref matrix);
                        _dwmMatrixOverridden = LastMatrixApplied;
                    }
                    else
                    {
                        RestoreDwmMatrixIfNeeded();
                        LastMatrixApplied = anyHwApplied;
                    }
                }
                else
                {
                    RestoreDwmMatrixIfNeeded();
                    LastMatrixApplied = false;
                }
            }
            else
            {
                LastMatrixApplied = anyHwApplied;
            }

            // 3. Per-Monitor 16-bit Hardware Gamma LUT (gdi32.dll SetDeviceGammaRamp)
            ApplyLutInternal(profile, shouldApply, effectiveDevice, adaptiveExtraBoost);
        }
    }

    private void RestoreDwmMatrixIfNeeded(bool force = false)
    {
        if (!_magInitialized || (!force && !_dwmMatrixOverridden))
            return;

        var restoreMat = _hasOriginalMagEffect ? _originalMagEffect : MagColorEffect.Identity();
        MagnificationApi.MagSetFullscreenColorEffect(ref restoreMat);
        _dwmMatrixOverridden = false;
    }

    /// <summary>
    /// Fast path for real-time Adaptive Dark-Scene Brightening: updates only the 16-bit hardware LUT
    /// without touching GPU hardware CSC or DWM color matrix.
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
        bool isLutNeutral = profile.IsLutIdentity() && Math.Abs(adaptiveExtraBoost) < 0.05;
        GammaRamp? activeRamp = shouldApply && !isLutNeutral
            ? GammaRampBuilder.Build(profile, adaptiveExtraBoost)
            : null;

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
            _hwDisplayColor.RestoreAll();
            RestoreDwmMatrixIfNeeded(force: true);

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
            _hwDisplayColor.InvalidateAppliedCache();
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
                    try
                    {
                        _hwDisplayColor.InvalidateAppliedCache();
                        ReapplyCurrent();
                    }
                    catch { }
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

            _hwDisplayColor.Dispose(restoreDefaults);

            if (restoreDefaults)
            {
                RestoreDwmMatrixIfNeeded(force: true);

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
