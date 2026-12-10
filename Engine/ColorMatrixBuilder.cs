using OnyxColor.Models;
using OnyxColor.Native;

namespace OnyxColor.Engine;

/// <summary>
/// Builds row-vector 5x5 color matrices compatible with Windows DWM Magnification API (MAGCOLOREFFECT).
/// Convention: [R', G', B', A', 1] = [R, G, B, A, 1] * M.
/// Supports Digital Vibrance up to 300%, Exposure EV, Kelvin Temperature, Hue, Contrast, RGB Gain/Offset, and Filters.
/// </summary>
public static class ColorMatrixBuilder
{
    private const float LumR = 0.2126f;
    private const float LumG = 0.7152f;
    private const float LumB = 0.0722f;

    public static MagColorEffect Build(ColorProfile p)
    {
        var m = MagColorEffect.Identity();

        // 1. Photographic Exposure (2^EV) + Color Temperature (Kelvin) + Tint + Blue Light Filter + RGB Gain
        float exposureMul = MathF.Pow(2f, Math.Clamp((float)p.ExposureEv, -1.5f, 1.5f));
        var (tempR, tempG, tempB) = KelvinToNormalizedRgb((float)p.TemperatureKelvin);
        float tintFactor = (float)(p.Tint / 100.0); // -0.5..+0.5
        float tintG = 1f - tintFactor * 0.22f;
        float tintR = 1f + tintFactor * 0.11f;
        float tintB = 1f + tintFactor * 0.11f;

        float blueCut = Math.Clamp((float)(p.BlueLightFilter / 100.0), 0f, 1f);
        float blR = 1f;
        float blG = 1f - blueCut * 0.16f;
        float blB = 1f - blueCut * 0.58f;

        float gainR = exposureMul * (float)(p.RedGain / 100.0) * tempR * tintR * blR;
        float gainG = exposureMul * (float)(p.GreenGain / 100.0) * tempG * tintG * blG;
        float gainB = exposureMul * (float)(p.BlueGain / 100.0) * tempB * tintB * blB;

        if (MathF.Abs(gainR - 1f) > 0.0005f || MathF.Abs(gainG - 1f) > 0.0005f || MathF.Abs(gainB - 1f) > 0.0005f)
        {
            m = Multiply(m, CreateScale(gainR, gainG, gainB));
        }

        // 2. Digital Vibrance / Saturation up to 300% (Rec.709 luminance-preserving)
        float sat = Math.Clamp((float)(p.DigitalVibrance / 100.0), 0f, 3.0f);
        if (MathF.Abs(sat - 1f) > 0.0005f)
        {
            m = Multiply(m, CreateSaturation(sat));
        }

        // 3. Hue Rotation (around luminance-balanced gray axis)
        float hueDeg = (float)p.Hue;
        if (MathF.Abs(hueDeg) > 0.05f)
        {
            m = Multiply(m, CreateHueRotation(hueDeg));
        }

        // 4. Contrast (pivoted at 0.5) + Brightness + Per-Channel Offset
        float contrast = Math.Clamp((float)(p.Contrast / 100.0), 0.1f, 3.0f);
        float brightness = Math.Clamp((float)(p.Brightness / 100.0), -0.8f, 0.8f);
        float offR = brightness + (float)(p.RedOffset / 100.0);
        float offG = brightness + (float)(p.GreenOffset / 100.0);
        float offB = brightness + (float)(p.BlueOffset / 100.0);

        if (MathF.Abs(contrast - 1f) > 0.0005f || MathF.Abs(offR) > 0.0005f || MathF.Abs(offG) > 0.0005f || MathF.Abs(offB) > 0.0005f)
        {
            float pivot = 0.5f * (1f - contrast);
            var cb = MagColorEffect.Identity();
            cb[0, 0] = contrast;
            cb[1, 1] = contrast;
            cb[2, 2] = contrast;
            cb[4, 0] = pivot + offR;
            cb[4, 1] = pivot + offG;
            cb[4, 2] = pivot + offB;
            m = Multiply(m, cb);
        }

        // 5. Special Color Filters
        if (p.FilterMode != ColorFilterMode.None)
        {
            m = Multiply(m, CreateFilterMatrix(p.FilterMode));
        }

        return m;
    }

    public static (byte R, byte G, byte B) TransformRgb(in MagColorEffect m, byte r, byte g, byte b)
    {
        float fr = r / 255f;
        float fg = g / 255f;
        float fb = b / 255f;

        float nr = fr * m[0, 0] + fg * m[1, 0] + fb * m[2, 0] + m[4, 0];
        float ng = fr * m[0, 1] + fg * m[1, 1] + fb * m[2, 1] + m[4, 1];
        float nb = fr * m[0, 2] + fg * m[1, 2] + fb * m[2, 2] + m[4, 2];

        return (
            (byte)Math.Clamp((int)MathF.Round(nr * 255f), 0, 255),
            (byte)Math.Clamp((int)MathF.Round(ng * 255f), 0, 255),
            (byte)Math.Clamp((int)MathF.Round(nb * 255f), 0, 255)
        );
    }

    public static MagColorEffect Multiply(in MagColorEffect a, in MagColorEffect b)
    {
        var result = new MagColorEffect();
        for (int r = 0; r < 5; r++)
        {
            for (int c = 0; c < 5; c++)
            {
                float sum = 0f;
                for (int k = 0; k < 5; k++)
                {
                    sum += a[r, k] * b[k, c];
                }
                result[r, c] = sum;
            }
        }
        return result;
    }

    public static MagColorEffect CreateScale(float r, float g, float b)
    {
        var m = MagColorEffect.Identity();
        m[0, 0] = r;
        m[1, 1] = g;
        m[2, 2] = b;
        return m;
    }

    public static MagColorEffect CreateSaturation(float s)
    {
        float sr = (1f - s) * LumR;
        float sg = (1f - s) * LumG;
        float sb = (1f - s) * LumB;

        var m = MagColorEffect.Identity();
        m[0, 0] = sr + s; m[0, 1] = sr;     m[0, 2] = sr;
        m[1, 0] = sg;     m[1, 1] = sg + s; m[1, 2] = sg;
        m[2, 0] = sb;     m[2, 1] = sb;     m[2, 2] = sb + s;
        return m;
    }

    public static MagColorEffect CreateHueRotation(float degrees)
    {
        float rad = degrees * MathF.PI / 180f;
        float cos = MathF.Cos(rad);
        float sin = MathF.Sin(rad);

        var m = MagColorEffect.Identity();
        m[0, 0] = LumR + cos * (1f - LumR) + sin * (-LumR);
        m[0, 1] = LumR + cos * (-LumR) + sin * 0.143f;
        m[0, 2] = LumR + cos * (-LumR) + sin * (-(1f - LumR));

        m[1, 0] = LumG + cos * (-LumG) + sin * (-LumG);
        m[1, 1] = LumG + cos * (1f - LumG) + sin * 0.140f;
        m[1, 2] = LumG + cos * (-LumG) + sin * LumG;

        m[2, 0] = LumB + cos * (-LumB) + sin * (1f - LumB);
        m[2, 1] = LumB + cos * (-LumB) + sin * (-0.283f);
        m[2, 2] = LumB + cos * (1f - LumB) + sin * LumB;
        return m;
    }

    public static MagColorEffect CreateFilterMatrix(ColorFilterMode mode)
    {
        var m = MagColorEffect.Identity();
        switch (mode)
        {
            case ColorFilterMode.Grayscale:
                return CreateSaturation(0f);

            case ColorFilterMode.Invert:
                m[0, 0] = -1f; m[1, 1] = -1f; m[2, 2] = -1f;
                m[4, 0] = 1f;  m[4, 1] = 1f;  m[4, 2] = 1f;
                return m;

            case ColorFilterMode.Sepia:
                m[0, 0] = 0.393f; m[0, 1] = 0.349f; m[0, 2] = 0.272f;
                m[1, 0] = 0.769f; m[1, 1] = 0.686f; m[1, 2] = 0.534f;
                m[2, 0] = 0.189f; m[2, 1] = 0.168f; m[2, 2] = 0.131f;
                return m;

            case ColorFilterMode.EnemyHighlight:
                // Competitive FPS filter: emphasizes red/amber/yellow silhouettes while keeping neutral grays/whites balanced
                m[0, 0] = 1.36f;  m[0, 1] = -0.10f; m[0, 2] = -0.10f;
                m[1, 0] = -0.18f; m[1, 1] = 1.16f;  m[1, 2] = -0.04f;
                m[2, 0] = -0.18f; m[2, 1] = -0.06f; m[2, 2] = 1.14f;
                return m;

            case ColorFilterMode.ProtanopiaAssist:
                m[0, 0] = 0.80f; m[0, 1] = 0.20f; m[0, 2] = 0.25f;
                m[1, 0] = 0.00f; m[1, 1] = 0.90f; m[1, 2] = -0.10f;
                m[2, 0] = 0.00f; m[2, 1] = 0.00f; m[2, 2] = 1.00f;
                return m;

            case ColorFilterMode.DeuteranopiaAssist:
                m[0, 0] = 1.05f; m[0, 1] = -0.05f; m[0, 2] = 0.00f;
                m[1, 0] = 0.22f; m[1, 1] = 0.78f;  m[1, 2] = 0.24f;
                m[2, 0] = 0.00f; m[2, 1] = 0.00f;  m[2, 2] = 0.92f;
                return m;

            case ColorFilterMode.TritanopiaAssist:
                m[0, 0] = 1.00f; m[0, 1] = 0.00f;  m[0, 2] = 0.00f;
                m[1, 0] = 0.18f; m[1, 1] = 0.88f;  m[1, 2] = 0.00f;
                m[2, 0] = 0.22f; m[2, 1] = -0.14f; m[2, 2] = 0.90f;
                return m;

            default:
                return m;
        }
    }

    public static (float R, float G, float B) KelvinToNormalizedRgb(float kelvin)
    {
        if (MathF.Abs(kelvin - 6500f) < 15f)
            return (1f, 1f, 1f);

        var (r, g, b) = KelvinRaw(kelvin);
        var (r65, g65, b65) = KelvinRaw(6500f);

        float nr = r / r65;
        float ng = g / g65;
        float nb = b / b65;

        float max = MathF.Max(nr, MathF.Max(ng, nb));
        if (max > 1f)
        {
            nr /= max;
            ng /= max;
            nb /= max;
        }
        return (nr, ng, nb);
    }

    private static (float R, float G, float B) KelvinRaw(float kelvin)
    {
        float temp = Math.Clamp(kelvin, 1500f, 15000f) / 100f;
        float r, g, b;

        if (temp <= 66f)
        {
            r = 255f;
            g = 99.4708025861f * MathF.Log(temp) - 161.1195681661f;
            b = temp <= 19f ? 0f : 138.5177312231f * MathF.Log(temp - 10f) - 305.0447927307f;
        }
        else
        {
            r = 329.698727446f * MathF.Pow(temp - 60f, -0.1332047592f);
            g = 288.1221695283f * MathF.Pow(temp - 60f, -0.0755148492f);
            b = 255f;
        }

        return (
            Math.Clamp(r / 255f, 0.05f, 1f),
            Math.Clamp(g / 255f, 0.05f, 1f),
            Math.Clamp(b / 255f, 0.05f, 1f)
        );
    }
}
