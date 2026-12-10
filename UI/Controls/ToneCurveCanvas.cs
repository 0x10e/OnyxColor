using System.Windows;
using System.Windows.Media;

namespace OnyxColor.UI.Controls;

/// <summary>
/// Ultra-lightweight native DrawingContext renderer for the 256-point R/G/B hardware gamma LUT curve.
/// </summary>
public sealed class ToneCurveCanvas : FrameworkElement
{
    private double[] _red = [];
    private double[] _green = [];
    private double[] _blue = [];

    private static readonly System.Windows.Media.Pen GridPen = CreateFrozenPen(System.Windows.Media.Color.FromRgb(26, 26, 35), 1.0);
    private static readonly System.Windows.Media.Pen DiagPen = CreateFrozenDashedPen(System.Windows.Media.Color.FromRgb(48, 48, 62), 1.0);
    private static readonly System.Windows.Media.Pen UnifiedPen = CreateFrozenPen(System.Windows.Media.Color.FromRgb(240, 240, 245), 1.8);
    private static readonly System.Windows.Media.Pen RedPen = CreateFrozenPen(System.Windows.Media.Color.FromRgb(248, 113, 113), 1.6);
    private static readonly System.Windows.Media.Pen GreenPen = CreateFrozenPen(System.Windows.Media.Color.FromRgb(52, 211, 153), 1.6);
    private static readonly System.Windows.Media.Pen BluePen = CreateFrozenPen(System.Windows.Media.Color.FromRgb(96, 165, 250), 1.6);
    private static readonly System.Windows.Media.Brush BgBrush = CreateFrozenBrush(System.Windows.Media.Color.FromRgb(11, 11, 15));

    public void UpdateCurves(double[] red, double[] green, double[] blue)
    {
        _red = red;
        _green = green;
        _blue = blue;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 4 || h <= 4) return;

        dc.DrawRoundedRectangle(BgBrush, GridPen, new Rect(0.5, 0.5, w - 1, h - 1), 6, 6);

        const double pad = 8;
        double pw = w - pad * 2;
        double ph = h - pad * 2;
        if (pw <= 4 || ph <= 4) return;

        // 4x4 subtle calibration grid
        for (int i = 1; i < 4; i++)
        {
            double gx = pad + pw * i / 4.0;
            double gy = pad + ph * i / 4.0;
            dc.DrawLine(GridPen, new System.Windows.Point(gx, pad), new System.Windows.Point(gx, pad + ph));
            dc.DrawLine(GridPen, new System.Windows.Point(pad, gy), new System.Windows.Point(pad + pw, gy));
        }

        // Identity diagonal reference
        dc.DrawLine(DiagPen, new System.Windows.Point(pad, pad + ph), new System.Windows.Point(pad + pw, pad));

        if (_red.Length != 256 || _green.Length != 256 || _blue.Length != 256)
            return;

        bool channelsSeparated = false;
        for (int i = 0; i < 256; i += 8)
        {
            if (Math.Abs(_red[i] - _green[i]) > 0.005 || Math.Abs(_green[i] - _blue[i]) > 0.005)
            {
                channelsSeparated = true;
                break;
            }
        }

        if (channelsSeparated)
        {
            DrawCurve(dc, _red, RedPen, pad, pw, ph);
            DrawCurve(dc, _green, GreenPen, pad, pw, ph);
            DrawCurve(dc, _blue, BluePen, pad, pw, ph);
        }
        else
        {
            DrawCurve(dc, _red, UnifiedPen, pad, pw, ph);
        }
    }

    private static void DrawCurve(DrawingContext dc, double[] values, System.Windows.Media.Pen pen, double pad, double pw, double ph)
    {
        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            for (int i = 0; i < 256; i += 4)
            {
                double x = pad + (i / 255.0) * pw;
                double y = pad + (1.0 - Math.Clamp(values[i], 0.0, 1.0)) * ph;
                var pt = new System.Windows.Point(x, y);
                if (i == 0) ctx.BeginFigure(pt, false, false);
                else ctx.LineTo(pt, true, true);
            }
            double lastY = pad + (1.0 - Math.Clamp(values[255], 0.0, 1.0)) * ph;
            ctx.LineTo(new System.Windows.Point(pad + pw, lastY), true, true);
        }
        geom.Freeze();
        dc.DrawGeometry(null, pen, geom);
    }

    private static System.Windows.Media.Pen CreateFrozenPen(System.Windows.Media.Color color, double thickness)
    {
        var pen = new System.Windows.Media.Pen(CreateFrozenBrush(color), thickness);
        pen.Freeze();
        return pen;
    }

    private static System.Windows.Media.Pen CreateFrozenDashedPen(System.Windows.Media.Color color, double thickness)
    {
        var pen = new System.Windows.Media.Pen(CreateFrozenBrush(color), thickness)
        {
            DashStyle = new DashStyle([3, 4], 0)
        };
        pen.Freeze();
        return pen;
    }

    private static SolidColorBrush CreateFrozenBrush(System.Windows.Media.Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }
}
