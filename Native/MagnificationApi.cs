using System.Runtime.InteropServices;

namespace OnyxColor.Native;

[StructLayout(LayoutKind.Sequential)]
public unsafe struct MagColorEffect
{
    public fixed float Transform[25];

    public static MagColorEffect Identity()
    {
        var effect = new MagColorEffect();
        effect.Transform[0] = 1f;
        effect.Transform[6] = 1f;
        effect.Transform[12] = 1f;
        effect.Transform[18] = 1f;
        effect.Transform[24] = 1f;
        return effect;
    }

    public float this[int row, int col]
    {
        get => Transform[row * 5 + col];
        set => Transform[row * 5 + col] = value;
    }

    public bool IsApproximatelyIdentity(float epsilon = 0.0005f)
    {
        for (int r = 0; r < 5; r++)
        {
            for (int c = 0; c < 5; c++)
            {
                float expected = (r == c) ? 1f : 0f;
                if (MathF.Abs(Transform[r * 5 + c] - expected) > epsilon)
                    return false;
            }
        }
        return true;
    }
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct MagTransform
{
    public fixed float V[9];

    public static MagTransform Identity()
    {
        var t = new MagTransform();
        t.V[0] = 1f;
        t.V[4] = 1f;
        t.V[8] = 1f;
        return t;
    }
}

[StructLayout(LayoutKind.Sequential)]
public struct NativeRect
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;

    public int Width => Right - Left;
    public int Height => Bottom - Top;

    public bool EqualsRect(NativeRect other) =>
        Left == other.Left && Top == other.Top && Right == other.Right && Bottom == other.Bottom;
}

public static class MagnificationApi
{
    private const string Dll = "Magnification.dll";
    public const uint MW_FILTERMODE_EXCLUDE = 0;
    public const uint MW_FILTERMODE_INCLUDE = 1;

    [DllImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool MagInitialize();

    [DllImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool MagUninitialize();

    [DllImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool MagSetFullscreenColorEffect(ref MagColorEffect pEffect);

    [DllImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool MagGetFullscreenColorEffect(out MagColorEffect pEffect);

    [DllImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool MagSetWindowSource(IntPtr hwnd, NativeRect rect);

    [DllImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool MagSetWindowTransform(IntPtr hwnd, ref MagTransform pTransform);

    [DllImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool MagSetColorEffect(IntPtr hwnd, ref MagColorEffect pEffect);

    [DllImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool MagSetWindowFilterList(IntPtr hwnd, uint dwFilterMode, int count, IntPtr[] pHWND);
}
