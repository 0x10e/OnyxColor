using System.Runtime.InteropServices;
using System.Text;
using OnyxColor.Models;

namespace OnyxColor.Native;

/// <summary>
/// Zero-FPS-loss per-monitor GPU hardware display color backend (AMD ADL + NVIDIA NVAPI).
/// Runs directly in the GPU display controller's hardware CSC (Color Space Conversion) pipeline
/// at full native refresh rate (180Hz/240Hz/360Hz+) with 0ms added latency, 0 overlay windows,
/// 0 DWM VRAM overhead, and full compatibility with Exclusive Fullscreen games.
/// Captures exact pre-launch driver values per monitor and faithfully restores them on bypass or exit.
/// </summary>
public sealed class HardwareDisplayColorApi : IDisposable
{
    private const int ADL_OK = 0;
    private const int ADL_OK_WARNING = 1;
    private const int ADL_DISPLAY_COLOR_BRIGHTNESS = 1;
    private const int ADL_DISPLAY_COLOR_CONTRAST = 2;
    private const int ADL_DISPLAY_COLOR_SATURATION = 4;
    private const int ADL_DISPLAY_COLOR_HUE = 8;
    private const int ADL_DISPLAY_CONNECTED_AND_MAPPED = 0x00000003;

    private const uint NVAPI_ID_INITIALIZE = 0x0150E828;
    private const uint NVAPI_ID_UNLOAD = 0xD22BDD7E;
    private const uint NVAPI_ID_ENUM_DISPLAY_HANDLE = 0x9ABDD40D;
    private const uint NVAPI_ID_GET_DISPLAY_NAME = 0x22A78B05;
    private const uint NVAPI_ID_GET_DVC_INFO_EX = 0x0E45002D;
    private const uint NVAPI_ID_SET_DVC_LEVEL_EX = 0x4A82C2B1;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr AdlMallocDelegate(int size);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Main_Control_Create(AdlMallocDelegate callback, int enumConnectedAdapters);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Main_Control_Destroy();

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Adapter_NumberOfAdapters_Get(out int numAdapters);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Adapter_AdapterInfo_Get(IntPtr info, int inputSize);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Display_DisplayInfo_Get(int adapterIndex, out int numDisplays, out IntPtr info, int forceDetect);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Display_Color_Get(
        int adapterIndex, int displayIndex, int colorType,
        out int current, out int defaultVal, out int min, out int max, out int step);

    [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ADL_Display_Color_Set(int adapterIndex, int displayIndex, int colorType, int current);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct AdlAdapterInfo
    {
        public int Size;
        public int AdapterIndex;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Udid;
        public int BusNumber;
        public int DeviceNumber;
        public int FunctionNumber;
        public int VendorId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string AdapterName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string DisplayName;
        public int Present;
        public int Exist;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string DriverPath;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string DriverPathExt;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string PnpString;
        public int OsDisplayIndex;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AdlDisplayId
    {
        public int LogicalIndex;
        public int PhysicalIndex;
        public int LogicalAdapterIndex;
        public int PhysicalAdapterIndex;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct AdlDisplayInfo
    {
        public AdlDisplayId DisplayId;
        public int ControllerIndex;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string ManufacturerName;
        public int DisplayType;
        public int OutputType;
        public int Connector;
        public int InfoMask;
        public int InfoValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvDisplayDvcInfoEx
    {
        public uint Version;
        public int CurrentLevel;
        public int MinLevel;
        public int MaxLevel;
        public int DefaultLevel;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr NvApiQueryInterfaceDelegate(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvApiVoidDelegate();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvApiEnumDisplayHandleDelegate(uint thisEnum, out IntPtr displayHandle);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvApiGetDisplayNameDelegate(IntPtr displayHandle, [Out] byte[] displayName);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NvApiDvcInfoExDelegate(IntPtr displayHandle, uint outputId, ref NvDisplayDvcInfoEx dvcInfo);

    private struct HardwareChannel
    {
        public bool Supported;
        public int Original;
        public int Default;
        public int Min;
        public int Max;
        public int LastApplied;
    }

    private sealed class AdlDisplayState
    {
        public int LogicalAdapterIndex;
        public int LogicalDisplayIndex;
        public HardwareChannel Brightness;
        public HardwareChannel Contrast;
        public HardwareChannel Saturation;
        public HardwareChannel Hue;
    }

    private sealed class NvDisplayState
    {
        public IntPtr DisplayHandle;
        public HardwareChannel Vibrance;
    }

    private readonly object _sync = new();
    private readonly AdlMallocDelegate _adlMalloc = static size => Marshal.AllocCoTaskMem(size);

    private IntPtr _adlLibrary;
    private bool _adlReady;
    private readonly Dictionary<string, AdlDisplayState> _adlDisplays = new(StringComparer.OrdinalIgnoreCase);

    private IntPtr _nvLibrary;
    private bool _nvReady;
    private NvApiVoidDelegate? _nvUnload;
    private NvApiEnumDisplayHandleDelegate? _nvEnumDisplay;
    private NvApiGetDisplayNameDelegate? _nvGetDisplayName;
    private NvApiDvcInfoExDelegate? _nvGetDvcInfoEx;
    private NvApiDvcInfoExDelegate? _nvSetDvcLevelEx;
    private readonly Dictionary<string, NvDisplayState> _nvDisplays = new(StringComparer.OrdinalIgnoreCase);

    private bool _disposed;

    public bool IsAvailable => _adlDisplays.Count > 0 || _nvDisplays.Count > 0;

    public string BackendName
    {
        get
        {
            bool amd = _adlDisplays.Count > 0;
            bool nv = _nvDisplays.Count > 0;
            if (amd && nv) return "AMD ADL + NVIDIA NVAPI";
            if (amd) return "AMD ADL";
            if (nv) return "NVIDIA NVAPI";
            return "None";
        }
    }

    public HardwareDisplayColorApi()
    {
        TryInitializeAmdAdl();
        TryInitializeNvidiaNvApi();
        RefreshDisplays();
    }

    public bool SupportsDevice(string? deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName)) return false;
        lock (_sync)
        {
            return _adlDisplays.ContainsKey(deviceName) || _nvDisplays.ContainsKey(deviceName);
        }
    }

    public void RefreshDisplays()
    {
        lock (_sync)
        {
            if (_disposed) return;
            if (_adlReady) RefreshAmdDisplays();
            if (_nvReady) RefreshNvidiaDisplays();
        }
    }

    public void InvalidateAppliedCache()
    {
        lock (_sync)
        {
            if (_disposed) return;
            foreach (var adl in _adlDisplays.Values)
            {
                adl.Brightness.LastApplied = int.MinValue;
                adl.Contrast.LastApplied = int.MinValue;
                adl.Saturation.LastApplied = int.MinValue;
                adl.Hue.LastApplied = int.MinValue;
            }
            foreach (var nv in _nvDisplays.Values)
            {
                nv.Vibrance.LastApplied = int.MinValue;
            }
        }
    }

    /// <summary>
    /// Applies supported per-monitor color adjustments directly in GPU display hardware (0 FPS drop)
    /// and returns a residual ColorProfile containing only adjustments that still require DWM 5x5 matrix.
    /// </summary>
    public ColorProfile ApplyToDisplay(string deviceName, ColorProfile profile, out bool hardwareHandled)
    {
        hardwareHandled = false;
        var residual = profile.Clone();

        lock (_sync)
        {
            if (_disposed) return residual;

            if (_adlDisplays.TryGetValue(deviceName, out var adl))
            {
                hardwareHandled = true;

                // 1. Per-Monitor Hardware Saturation (Digital Vibrance 0..200% in GPU CSC)
                if (adl.Saturation.Supported)
                {
                    if (Math.Abs(profile.DigitalVibrance - 100.0) < 0.05)
                    {
                        if (TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_SATURATION, ref adl.Saturation, adl.Saturation.Original))
                            residual.DigitalVibrance = 100.0;
                    }
                    else
                    {
                        double baseSat = adl.Saturation.Original > 0 ? adl.Saturation.Original : 100.0;
                        double desired = baseSat * (profile.DigitalVibrance / 100.0);
                        int hwVal = Math.Clamp((int)Math.Round(desired), adl.Saturation.Min, adl.Saturation.Max);
                        if (TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_SATURATION, ref adl.Saturation, hwVal))
                        {
                            if (hwVal > 0)
                            {
                                double ratio = desired / hwVal;
                                residual.DigitalVibrance = Math.Abs(ratio - 1.0) < 0.008
                                    ? 100.0
                                    : Math.Clamp(ratio * 100.0, 0.0, 300.0);
                            }
                            else
                            {
                                residual.DigitalVibrance = desired <= 0.5 ? 100.0 : profile.DigitalVibrance;
                            }
                        }
                    }
                }

                // 2. Per-Monitor Hardware Contrast (0..200% in GPU CSC)
                if (adl.Contrast.Supported)
                {
                    if (Math.Abs(profile.Contrast - 100.0) < 0.05)
                    {
                        if (TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_CONTRAST, ref adl.Contrast, adl.Contrast.Original))
                            residual.Contrast = 100.0;
                    }
                    else
                    {
                        double baseCon = adl.Contrast.Original > 0 ? adl.Contrast.Original : 100.0;
                        double desired = baseCon * (profile.Contrast / 100.0);
                        int hwVal = Math.Clamp((int)Math.Round(desired), adl.Contrast.Min, adl.Contrast.Max);
                        if (TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_CONTRAST, ref adl.Contrast, hwVal))
                        {
                            if (hwVal > 0)
                            {
                                double ratio = desired / hwVal;
                                residual.Contrast = Math.Abs(ratio - 1.0) < 0.008
                                    ? 100.0
                                    : Math.Clamp(ratio * 100.0, 10.0, 300.0);
                            }
                            else
                            {
                                residual.Contrast = desired <= 0.5 ? 100.0 : profile.Contrast;
                            }
                        }
                    }
                }

                // 3. Per-Monitor Hardware Brightness (-100..+100 in GPU CSC)
                if (adl.Brightness.Supported)
                {
                    if (Math.Abs(profile.Brightness) < 0.05)
                    {
                        if (TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_BRIGHTNESS, ref adl.Brightness, adl.Brightness.Original))
                            residual.Brightness = 0.0;
                    }
                    else
                    {
                        double desired = adl.Brightness.Original + profile.Brightness;
                        int hwVal = Math.Clamp((int)Math.Round(desired), adl.Brightness.Min, adl.Brightness.Max);
                        if (TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_BRIGHTNESS, ref adl.Brightness, hwVal))
                        {
                            double rem = desired - hwVal;
                            residual.Brightness = Math.Abs(rem) < 0.5 ? 0.0 : rem;
                        }
                    }
                }

                // 4. Per-Monitor Hardware Hue (-30..+30 deg in GPU CSC)
                if (adl.Hue.Supported)
                {
                    if (Math.Abs(profile.Hue) < 0.05)
                    {
                        if (TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_HUE, ref adl.Hue, adl.Hue.Original))
                            residual.Hue = 0.0;
                    }
                    else
                    {
                        double desired = adl.Hue.Original + profile.Hue;
                        int hwVal = Math.Clamp((int)Math.Round(desired), adl.Hue.Min, adl.Hue.Max);
                        if (TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_HUE, ref adl.Hue, hwVal))
                        {
                            double rem = desired - hwVal;
                            residual.Hue = Math.Abs(rem) < 0.5 ? 0.0 : rem;
                        }
                    }
                }

                return residual;
            }

            if (_nvDisplays.TryGetValue(deviceName, out var nv) && nv.Vibrance.Supported)
            {
                hardwareHandled = true;
                int def = nv.Vibrance.Default;
                int max = nv.Vibrance.Max;
                int min = nv.Vibrance.Min;

                if (Math.Abs(profile.DigitalVibrance - 100.0) < 0.05)
                {
                    if (TrySetNvVibrance(nv, nv.Vibrance.Original))
                        residual.DigitalVibrance = 100.0;
                }
                else if (profile.DigitalVibrance > 100.0 && max > def)
                {
                    double origFactor = 1.0 + (double)(nv.Vibrance.Original - def) / (max - def);
                    double desiredFactor = origFactor * (profile.DigitalVibrance / 100.0);
                    double hwRatio = Math.Clamp(desiredFactor - 1.0, 0.0, 1.0);
                    int hwLevel = Math.Clamp(def + (int)Math.Round(hwRatio * (max - def)), min, max);

                    if (TrySetNvVibrance(nv, hwLevel))
                    {
                        double achievedFactor = 1.0 + (double)(hwLevel - def) / (max - def);
                        double remRatio = achievedFactor > 0.01 ? desiredFactor / achievedFactor : 1.0;
                        residual.DigitalVibrance = Math.Abs(remRatio - 1.0) < 0.008
                            ? 100.0
                            : Math.Clamp(remRatio * 100.0, 0.0, 300.0);
                    }
                }
                else if (profile.DigitalVibrance < 100.0 && min < def)
                {
                    double frac = Math.Clamp(profile.DigitalVibrance / 100.0, 0.0, 1.0);
                    int hwLevel = Math.Clamp(min + (int)Math.Round(frac * (def - min)), min, max);
                    if (TrySetNvVibrance(nv, hwLevel))
                        residual.DigitalVibrance = 100.0;
                }
                else
                {
                    // Hardware cannot desaturate below default; keep original and let native DWM matrix handle it
                    TrySetNvVibrance(nv, nv.Vibrance.Original);
                }
            }
        }

        return residual;
    }

    public void RestoreDisplay(string deviceName)
    {
        lock (_sync)
        {
            if (_disposed) return;

            if (_adlDisplays.TryGetValue(deviceName, out var adl))
            {
                if (adl.Saturation.Supported) TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_SATURATION, ref adl.Saturation, adl.Saturation.Original);
                if (adl.Contrast.Supported) TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_CONTRAST, ref adl.Contrast, adl.Contrast.Original);
                if (adl.Brightness.Supported) TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_BRIGHTNESS, ref adl.Brightness, adl.Brightness.Original);
                if (adl.Hue.Supported) TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_HUE, ref adl.Hue, adl.Hue.Original);
            }

            if (_nvDisplays.TryGetValue(deviceName, out var nv) && nv.Vibrance.Supported)
            {
                TrySetNvVibrance(nv, nv.Vibrance.Original);
            }
        }
    }

    public void RestoreAll()
    {
        lock (_sync)
        {
            if (_disposed) return;

            foreach (var adl in _adlDisplays.Values)
            {
                if (adl.Saturation.Supported) TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_SATURATION, ref adl.Saturation, adl.Saturation.Original);
                if (adl.Contrast.Supported) TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_CONTRAST, ref adl.Contrast, adl.Contrast.Original);
                if (adl.Brightness.Supported) TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_BRIGHTNESS, ref adl.Brightness, adl.Brightness.Original);
                if (adl.Hue.Supported) TrySetAdlChannel(adl, ADL_DISPLAY_COLOR_HUE, ref adl.Hue, adl.Hue.Original);
            }

            foreach (var nv in _nvDisplays.Values)
            {
                if (nv.Vibrance.Supported)
                    TrySetNvVibrance(nv, nv.Vibrance.Original);
            }
        }
    }

    private void TryInitializeAmdAdl()
    {
        try
        {
            if (!NativeLibrary.TryLoad("atiadlxx.dll", out _adlLibrary))
                return;

            int rc = ADL_Main_Control_Create(_adlMalloc, 1);
            if (rc == ADL_OK || rc == ADL_OK_WARNING)
                _adlReady = true;
        }
        catch
        {
            _adlReady = false;
        }
    }

    private void RefreshAmdDisplays()
    {
        try
        {
            if (ADL_Adapter_NumberOfAdapters_Get(out int numAdapters) != ADL_OK || numAdapters <= 0)
                return;

            int adapterSize = Marshal.SizeOf<AdlAdapterInfo>();
            IntPtr adapterBuf = Marshal.AllocCoTaskMem(adapterSize * numAdapters);
            var gdiByAdapterIndex = new Dictionary<int, string>();
            var queriedPhysicalBuses = new HashSet<(int Bus, int Dev, int Func)>();
            var queryAdapterIndices = new List<int>();

            try
            {
                if (ADL_Adapter_AdapterInfo_Get(adapterBuf, adapterSize * numAdapters) != ADL_OK)
                    return;

                for (int i = 0; i < numAdapters; i++)
                {
                    var info = Marshal.PtrToStructure<AdlAdapterInfo>(IntPtr.Add(adapterBuf, i * adapterSize));
                    if (info.Present == 0) continue;

                    if (!string.IsNullOrWhiteSpace(info.DisplayName))
                        gdiByAdapterIndex[info.AdapterIndex] = info.DisplayName.Trim();

                    if (queriedPhysicalBuses.Add((info.BusNumber, info.DeviceNumber, info.FunctionNumber)))
                        queryAdapterIndices.Add(info.AdapterIndex);
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(adapterBuf);
            }

            var activeDevices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int displaySize = Marshal.SizeOf<AdlDisplayInfo>();

            foreach (int adapterIdx in queryAdapterIndices)
            {
                if (ADL_Display_DisplayInfo_Get(adapterIdx, out int numDisplays, out IntPtr displayBuf, 0) != ADL_OK ||
                    displayBuf == IntPtr.Zero)
                    continue;

                try
                {
                    for (int i = 0; i < numDisplays; i++)
                    {
                        var disp = Marshal.PtrToStructure<AdlDisplayInfo>(IntPtr.Add(displayBuf, i * displaySize));
                        if ((disp.InfoValue & ADL_DISPLAY_CONNECTED_AND_MAPPED) != ADL_DISPLAY_CONNECTED_AND_MAPPED)
                            continue;

                        int logAdapter = disp.DisplayId.LogicalAdapterIndex;
                        int logDisplay = disp.DisplayId.LogicalIndex;
                        if (!gdiByAdapterIndex.TryGetValue(logAdapter, out string? gdiName) || string.IsNullOrWhiteSpace(gdiName))
                            continue;

                        activeDevices.Add(gdiName);

                        if (_adlDisplays.TryGetValue(gdiName, out var existing))
                        {
                            existing.LogicalAdapterIndex = logAdapter;
                            existing.LogicalDisplayIndex = logDisplay;
                        }
                        else
                        {
                            var state = new AdlDisplayState
                            {
                                LogicalAdapterIndex = logAdapter,
                                LogicalDisplayIndex = logDisplay,
                                Brightness = QueryAdlChannel(logAdapter, logDisplay, ADL_DISPLAY_COLOR_BRIGHTNESS),
                                Contrast = QueryAdlChannel(logAdapter, logDisplay, ADL_DISPLAY_COLOR_CONTRAST),
                                Saturation = QueryAdlChannel(logAdapter, logDisplay, ADL_DISPLAY_COLOR_SATURATION),
                                Hue = QueryAdlChannel(logAdapter, logDisplay, ADL_DISPLAY_COLOR_HUE)
                            };

                            if (state.Saturation.Supported || state.Contrast.Supported || state.Brightness.Supported || state.Hue.Supported)
                                _adlDisplays[gdiName] = state;
                        }
                    }
                }
                finally
                {
                    Marshal.FreeCoTaskMem(displayBuf);
                }
            }

            foreach (var stale in _adlDisplays.Keys.Where(k => !activeDevices.Contains(k)).ToList())
                _adlDisplays.Remove(stale);
        }
        catch
        {
            // Ignore transient ADL enumeration errors
        }
    }

    private static HardwareChannel QueryAdlChannel(int adapterIdx, int displayIdx, int colorType)
    {
        try
        {
            int rc = ADL_Display_Color_Get(adapterIdx, displayIdx, colorType, out int cur, out int def, out int min, out int max, out _);
            if ((rc == ADL_OK || rc == ADL_OK_WARNING) && max > min)
            {
                return new HardwareChannel
                {
                    Supported = true,
                    Original = cur,
                    Default = def,
                    Min = min,
                    Max = max,
                    LastApplied = cur
                };
            }
        }
        catch { }
        return default;
    }

    private static bool TrySetAdlChannel(AdlDisplayState state, int colorType, ref HardwareChannel channel, int target)
    {
        if (!channel.Supported) return false;
        int clamped = Math.Clamp(target, channel.Min, channel.Max);
        if (channel.LastApplied == clamped) return true;

        try
        {
            int rc = ADL_Display_Color_Set(state.LogicalAdapterIndex, state.LogicalDisplayIndex, colorType, clamped);
            if (rc == ADL_OK || rc == ADL_OK_WARNING)
            {
                channel.LastApplied = clamped;
                return true;
            }
        }
        catch { }
        return false;
    }

    private void TryInitializeNvidiaNvApi()
    {
        try
        {
            if (!NativeLibrary.TryLoad("nvapi64.dll", out _nvLibrary))
                return;

            if (!NativeLibrary.TryGetExport(_nvLibrary, "nvapi_QueryInterface", out IntPtr qiPtr))
                return;

            var query = Marshal.GetDelegateForFunctionPointer<NvApiQueryInterfaceDelegate>(qiPtr);
            IntPtr initPtr = query(NVAPI_ID_INITIALIZE);
            IntPtr unloadPtr = query(NVAPI_ID_UNLOAD);
            IntPtr enumPtr = query(NVAPI_ID_ENUM_DISPLAY_HANDLE);
            IntPtr namePtr = query(NVAPI_ID_GET_DISPLAY_NAME);
            IntPtr getDvcPtr = query(NVAPI_ID_GET_DVC_INFO_EX);
            IntPtr setDvcPtr = query(NVAPI_ID_SET_DVC_LEVEL_EX);

            if (initPtr == IntPtr.Zero || enumPtr == IntPtr.Zero || namePtr == IntPtr.Zero ||
                getDvcPtr == IntPtr.Zero || setDvcPtr == IntPtr.Zero)
                return;

            var init = Marshal.GetDelegateForFunctionPointer<NvApiVoidDelegate>(initPtr);
            if (init() != 0)
                return;

            _nvUnload = unloadPtr != IntPtr.Zero ? Marshal.GetDelegateForFunctionPointer<NvApiVoidDelegate>(unloadPtr) : null;
            _nvEnumDisplay = Marshal.GetDelegateForFunctionPointer<NvApiEnumDisplayHandleDelegate>(enumPtr);
            _nvGetDisplayName = Marshal.GetDelegateForFunctionPointer<NvApiGetDisplayNameDelegate>(namePtr);
            _nvGetDvcInfoEx = Marshal.GetDelegateForFunctionPointer<NvApiDvcInfoExDelegate>(getDvcPtr);
            _nvSetDvcLevelEx = Marshal.GetDelegateForFunctionPointer<NvApiDvcInfoExDelegate>(setDvcPtr);
            _nvReady = true;
        }
        catch
        {
            _nvReady = false;
        }
    }

    private void RefreshNvidiaDisplays()
    {
        if (_nvEnumDisplay is null || _nvGetDisplayName is null || _nvGetDvcInfoEx is null)
            return;

        try
        {
            var activeDevices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var nameBuf = new byte[64];

            for (uint i = 0; i < 32; i++)
            {
                if (_nvEnumDisplay(i, out IntPtr handle) != 0 || handle == IntPtr.Zero)
                    break;

                Array.Clear(nameBuf);
                if (_nvGetDisplayName(handle, nameBuf) != 0)
                    continue;

                int nul = Array.IndexOf(nameBuf, (byte)0);
                string gdiName = Encoding.ASCII.GetString(nameBuf, 0, nul >= 0 ? nul : nameBuf.Length).Trim();
                if (string.IsNullOrWhiteSpace(gdiName))
                    continue;

                activeDevices.Add(gdiName);

                if (_nvDisplays.TryGetValue(gdiName, out var existing))
                {
                    existing.DisplayHandle = handle;
                }
                else
                {
                    var dvc = new NvDisplayDvcInfoEx
                    {
                        Version = (uint)Marshal.SizeOf<NvDisplayDvcInfoEx>() | (1u << 16)
                    };

                    if (_nvGetDvcInfoEx(handle, 0, ref dvc) == 0 && dvc.MaxLevel > dvc.MinLevel)
                    {
                        _nvDisplays[gdiName] = new NvDisplayState
                        {
                            DisplayHandle = handle,
                            Vibrance = new HardwareChannel
                            {
                                Supported = true,
                                Original = dvc.CurrentLevel,
                                Default = dvc.DefaultLevel,
                                Min = dvc.MinLevel,
                                Max = dvc.MaxLevel,
                                LastApplied = dvc.CurrentLevel
                            }
                        };
                    }
                }
            }

            foreach (var stale in _nvDisplays.Keys.Where(k => !activeDevices.Contains(k)).ToList())
                _nvDisplays.Remove(stale);
        }
        catch
        {
            // Ignore transient NVAPI enumeration errors
        }
    }

    private bool TrySetNvVibrance(NvDisplayState state, int targetLevel)
    {
        if (_nvSetDvcLevelEx is null || !state.Vibrance.Supported) return false;
        int clamped = Math.Clamp(targetLevel, state.Vibrance.Min, state.Vibrance.Max);
        if (state.Vibrance.LastApplied == clamped) return true;

        try
        {
            var dvc = new NvDisplayDvcInfoEx
            {
                Version = (uint)Marshal.SizeOf<NvDisplayDvcInfoEx>() | (1u << 16),
                CurrentLevel = clamped,
                MinLevel = state.Vibrance.Min,
                MaxLevel = state.Vibrance.Max,
                DefaultLevel = state.Vibrance.Default
            };
            if (_nvSetDvcLevelEx(state.DisplayHandle, 0, ref dvc) == 0)
            {
                state.Vibrance.LastApplied = clamped;
                return true;
            }
        }
        catch { }
        return false;
    }

    public void Dispose() => Dispose(restoreDefaults: true);

    public void Dispose(bool restoreDefaults)
    {
        lock (_sync)
        {
            if (_disposed) return;
            if (restoreDefaults)
                RestoreAll();
            _disposed = true;

            _adlDisplays.Clear();
            _nvDisplays.Clear();

            if (_adlReady)
            {
                try { ADL_Main_Control_Destroy(); } catch { }
                _adlReady = false;
            }
            if (_adlLibrary != IntPtr.Zero)
            {
                try { NativeLibrary.Free(_adlLibrary); } catch { }
                _adlLibrary = IntPtr.Zero;
            }

            if (_nvReady)
            {
                try { _nvUnload?.Invoke(); } catch { }
                _nvReady = false;
            }
            if (_nvLibrary != IntPtr.Zero)
            {
                try { NativeLibrary.Free(_nvLibrary); } catch { }
                _nvLibrary = IntPtr.Zero;
            }
        }
    }
}
