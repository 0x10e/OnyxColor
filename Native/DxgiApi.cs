using System.Runtime.InteropServices;

namespace OnyxColor.Native;

public sealed record GpuAdapterInfo(string Name, string Vendor, uint VendorId, ulong DedicatedVideoMemoryMb);

public static class DxgiApi
{
    private static readonly Guid IID_IDXGIFactory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");
    private const int DXGI_ERROR_NOT_FOUND = unchecked((int)0x887A0002);
    private const uint DXGI_ADAPTER_FLAG_SOFTWARE = 2;

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DXGI_ADAPTER_DESC1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public nuint DedicatedVideoMemory;
        public nuint DedicatedSystemMemory;
        public nuint SharedSystemMemory;
        public uint AdapterLuidLow;
        public int AdapterLuidHigh;
        public uint Flags;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAdapters1Delegate(IntPtr factory, uint index, out IntPtr adapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDesc1Delegate(IntPtr adapter, out DXGI_ADAPTER_DESC1 desc);

    public static List<GpuAdapterInfo> EnumerateHardwareGpus()
    {
        var results = new List<GpuAdapterInfo>();
        IntPtr factory = IntPtr.Zero;
        try
        {
            Guid iid = IID_IDXGIFactory1;
            if (CreateDXGIFactory1(ref iid, out factory) < 0 || factory == IntPtr.Zero)
                return results;

            IntPtr vtable = Marshal.ReadIntPtr(factory);
            // IDXGIFactory1::EnumAdapters1 is vtable slot 12
            var enumAdapters1 = Marshal.GetDelegateForFunctionPointer<EnumAdapters1Delegate>(
                Marshal.ReadIntPtr(vtable, 12 * IntPtr.Size));

            for (uint i = 0; i < 16; i++)
            {
                int hr = enumAdapters1(factory, i, out IntPtr adapter);
                if (hr == DXGI_ERROR_NOT_FOUND || hr < 0 || adapter == IntPtr.Zero)
                    break;

                try
                {
                    IntPtr adapterVtable = Marshal.ReadIntPtr(adapter);
                    // IDXGIAdapter1::GetDesc1 is vtable slot 10
                    var getDesc1 = Marshal.GetDelegateForFunctionPointer<GetDesc1Delegate>(
                        Marshal.ReadIntPtr(adapterVtable, 10 * IntPtr.Size));

                    if (getDesc1(adapter, out var desc) >= 0)
                    {
                        if ((desc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) != 0)
                            continue;

                        string vendor = desc.VendorId switch
                        {
                            0x10DE => "NVIDIA",
                            0x1002 or 0x1022 => "AMD",
                            0x8086 => "Intel",
                            0x1414 => "Microsoft",
                            _ => $"GPU (0x{desc.VendorId:X4})"
                        };

                        results.Add(new GpuAdapterInfo(
                            Name: desc.Description.Trim(),
                            Vendor: vendor,
                            VendorId: desc.VendorId,
                            DedicatedVideoMemoryMb: desc.DedicatedVideoMemory / (1024UL * 1024UL)
                        ));
                    }
                }
                finally
                {
                    Marshal.Release(adapter);
                }
            }
        }
        catch
        {
            // Ignore DXGI fallback errors
        }
        finally
        {
            if (factory != IntPtr.Zero)
                Marshal.Release(factory);
        }

        return results;
    }

    public static GpuAdapterInfo GetPrimaryGpu()
    {
        var gpus = EnumerateHardwareGpus();
        if (gpus.Count == 0)
            return new GpuAdapterInfo("Windows Display Adapter", "Universal", 0, 0);

        return gpus.OrderByDescending(g => g.DedicatedVideoMemoryMb).First();
    }
}
