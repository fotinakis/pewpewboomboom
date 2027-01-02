using System.Collections.Immutable;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App;

/// <summary>Interactive logarithmic EQ curve editor sharing exact biquad math with Core DSP.</summary>
public sealed class EqCurveCanvas : FrameworkElement
{
    public static readonly DependencyProperty BaseBandsProperty = DependencyProperty.Register(
        nameof(BaseBands),
        typeof(ImmutableArray<EqBand>),
        typeof(EqCurveCanvas),
        new FrameworkPropertyMetadata(EqPresets.DefaultCustomBands, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EffectiveBandsProperty = DependencyProperty.Register(
        nameof(EffectiveBands),
        typeof(ImmutableArray<EqBand>),
        typeof(EqCurveCanvas),
        new FrameworkPropertyMetadata(EqPresets.DefaultCustomBands, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PreampDbProperty = DependencyProperty.Register(
        nameof(PreampDb),
        typeof(double),
        typeof(EqCurveCanvas),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsEqActiveProperty = DependencyProperty.Register(
        nameof(IsEqActive),
        typeof(bool),
        typeof(EqCurveCanvas),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double PadLeft = 36;
    private const double PadRight = 14;
    private const double PadTop = 14;
    private const double PadBottom = 24;
    private const double HitRadius = 16;
    private const double SampleRate = 48000.0;
    private const int CurvePoints = 160;

    private static readonly double[] FreqGrid = [60, 250, 1000, 4000, 12000];
    private static readonly double[] DbGrid = [12, 6, 0, -6, -12];

    private static readonly Brush BackgroundBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x18)));
    private static readonly Brush CurveFillActive = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0xF7, 0xD0, 0x46)));
    private static readonly Brush CurveFillMuted = Freeze(new SolidColorBrush(Color.FromArgb(0x20, 0xAB, 0xAB, 0xA8)));
    private static readonly Brush AccentFill = Freeze(new SolidColorBrush(Color.FromRgb(0xF7, 0xD0, 0x46)));
    private static readonly Brush MutedFill = Freeze(new SolidColorBrush(Color.FromRgb(0xAB, 0xAB, 0xA8)));
    private static readonly Brush DarkText = Freeze(new SolidColorBrush(Color.FromRgb(0x16, 0x16, 0x16)));
    private static readonly Brush LightText = Freeze(new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF2)));
    private static readonly Brush LabelBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x88, 0x88, 0x84)));
    private static readonly Brush PillBg = Freeze(new SolidColorBrush(Color.FromArgb(0xE6, 0x26, 0x26, 0x26)));

    private static readonly Pen BorderPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3A))), 1));
    private static readonly Pen GridPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x28, 0x28, 0x28))), 1));
    private static readonly Pen ZeroPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x4C, 0x4C, 0x4C))), 1));
    private static readonly Pen CurvePenActive = Freeze(new Pen(AccentFill, 2));
    private static readonly Pen CurvePenMuted = Freeze(new Pen(MutedFill, 1.5));
    private static readonly Pen HandleRingPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF2))), 1.5));
    private static readonly Pen DisabledRingPen = Freeze(new Pen(LabelBrush, 1));

    private static readonly Typeface UiTypeface = new("Segoe UI Variable Text, Segoe UI");

    private int _dragIndex = -1;
    private int _hoverIndex = -1;

    public event Action<int, EqBand>? BandChanged;

    public ImmutableArray<EqBand> BaseBands
    {
        get => (ImmutableArray<EqBand>)GetValue(BaseBandsProperty);
        set => SetValue(BaseBandsProperty, value);
    }

    public ImmutableArray<EqBand> EffectiveBands
    {
        get => (ImmutableArray<EqBand>)GetValue(EffectiveBandsProperty);
        set => SetValue(EffectiveBandsProperty, value);
    }

    public double PreampDb
    {
        get => (double)GetValue(PreampDbProperty);
        set => SetValue(PreampDbProperty, value);
    }

    public bool IsEqActive
    {
        get => (bool)GetValue(IsEqActiveProperty);
        set => SetValue(IsEqActiveProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w < 80 || h < 80)
        {
            return;
        }

        var plot = new Rect(PadLeft, PadTop, w - PadLeft - PadRight, h - PadTop - PadBottom);
        drawingContext.DrawRoundedRectangle(BackgroundBrush, BorderPen, new Rect(0.5, 0.5, w - 1, h - 1), 8, 8);

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        DrawGrid(drawingContext, plot, dpi);
        DrawCurve(drawingContext, plot);
        DrawHandles(drawingContext, plot, dpi);

        if (PreampDb < -0.05)
        {
            var preamp = MakeText($"Preamp {EqCurveMath.FormatGain(PreampDb)}", 11, LabelBrush, dpi);
            drawingContext.DrawText(preamp, new Point(plot.Right - preamp.Width - 4, plot.Top + 2));
        }

        var activeIdx = _dragIndex >= 0 ? _dragIndex : _hoverIndex;
        if (!BaseBands.IsDefault && activeIdx >= 0 && activeIdx < BaseBands.Length)
        {
            DrawReadout(drawingContext, plot, BaseBands[activeIdx], dpi);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var pos = e.GetPosition(this);
        var hit = HitTestBand(pos);
        if (hit < 0)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            var band = BaseBands[hit];
            BandChanged?.Invoke(hit, band with { GainDb = 0.0, Enabled = true });
            e.Handled = true;
            return;
        }

        _dragIndex = hit;
        CaptureMouse();
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var pos = e.GetPosition(this);
        if (_dragIndex >= 0 && !BaseBands.IsDefault && _dragIndex < BaseBands.Length)
        {
            var plot = PlotRect();
            var freq = Math.Round(EqCurveMath.XToFrequency(pos.X - plot.X, plot.Width));
            var gain = Math.Round(EqCurveMath.YToGain(pos.Y - plot.Y, plot.Height) * 2.0) / 2.0;
            var current = BaseBands[_dragIndex];
            BandChanged?.Invoke(_dragIndex, current with { FrequencyHz = freq, GainDb = gain, Enabled = true });
            InvalidateVisual();
            return;
        }

        var hit = HitTestBand(pos);
        if (hit != _hoverIndex)
        {
            _hoverIndex = hit;
            Cursor = hit >= 0 ? Cursors.SizeAll : Cursors.Arrow;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragIndex >= 0)
        {
            _dragIndex = -1;
            ReleaseMouseCapture();
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        var hit = HitTestBand(e.GetPosition(this));
        if (hit >= 0 && !BaseBands.IsDefault && hit < BaseBands.Length)
        {
            var current = BaseBands[hit];
            BandChanged?.Invoke(hit, current with { Enabled = !current.Enabled });
            e.Handled = true;
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        var idx = _dragIndex >= 0 ? _dragIndex : HitTestBand(e.GetPosition(this));
        if (idx >= 0 && !BaseBands.IsDefault && idx < BaseBands.Length)
        {
            var current = BaseBands[idx];
            var nextQ = Math.Clamp(Math.Round((current.Q + (Math.Sign(e.Delta) * 0.15)) * 100.0) / 100.0, EqBand.MinQ, EqBand.MaxQ);
            BandChanged?.Invoke(idx, current with { Q = nextQ });
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _dragIndex = -1;
        InvalidateVisual();
    }

    private Rect PlotRect() => new(PadLeft, PadTop, Math.Max(1, ActualWidth - PadLeft - PadRight), Math.Max(1, ActualHeight - PadTop - PadBottom));

    private int HitTestBand(Point point)
    {
        if (BaseBands.IsDefaultOrEmpty)
        {
            return -1;
        }

        var plot = PlotRect();
        var best = -1;
        var bestDist = HitRadius * HitRadius;
        for (var i = 0; i < BaseBands.Length; i++)
        {
            var band = BaseBands[i];
            var x = plot.X + EqCurveMath.FrequencyToX(band.FrequencyHz, plot.Width);
            var y = plot.Y + EqCurveMath.GainToY(band.GainDb, plot.Height);
            var dx = point.X - x;
            var dy = point.Y - y;
            var dist = (dx * dx) + (dy * dy);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = i;
            }
        }

        return best;
    }

    private static void DrawGrid(DrawingContext dc, Rect plot, double dpi)
    {
        foreach (var hz in FreqGrid)
        {
            var x = plot.X + EqCurveMath.FrequencyToX(hz, plot.Width);
            dc.DrawLine(GridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            var label = hz >= 1000 ? $"{hz / 1000:0}k" : $"{hz:0}";
            var ft = MakeText(label, 10.5, LabelBrush, dpi);
            dc.DrawText(ft, new Point(x - (ft.Width * 0.5), plot.Bottom + 5));
        }

        foreach (var db in DbGrid)
        {
            var y = plot.Y + EqCurveMath.GainToY(db, plot.Height);
            dc.DrawLine(db == 0 ? ZeroPen : GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            var label = db > 0 ? $"+{db:0}" : $"{db:0}";
            var ft = MakeText(label, 10.5, LabelBrush, dpi);
            dc.DrawText(ft, new Point(plot.Left - ft.Width - 6, y - (ft.Height * 0.5)));
        }
    }

    private void DrawCurve(DrawingContext dc, Rect plot)
    {
        var bands = EffectiveBands.IsDefault ? EqPresets.DefaultCustomBands : EffectiveBands;
        var zeroY = plot.Y + EqCurveMath.GainToY(0, plot.Height);
        var points = new Point[CurvePoints];

        for (var i = 0; i < CurvePoints; i++)
        {
            var xLocal = plot.Width * i / (CurvePoints - 1);
            var freq = EqCurveMath.XToFrequency(xLocal, plot.Width);
            var db = BiquadMath.TotalResponseDb(bands, 0, freq, SampleRate);
            var y = plot.Y + EqCurveMath.GainToY(db, plot.Height);
            points[i] = new Point(plot.X + xLocal, y);
        }

        var fillGeo = new StreamGeometry();
        using (var ctx = fillGeo.Open())
        {
            ctx.BeginFigure(new Point(points[0].X, zeroY), isFilled: true, isClosed: true);
            ctx.PolyLineTo(points, isStroked: false, isSmoothJoin: true);
            ctx.LineTo(new Point(points[^1].X, zeroY), isStroked: false, isSmoothJoin: false);
        }

        fillGeo.Freeze();
        dc.DrawGeometry(IsEqActive ? CurveFillActive : CurveFillMuted, null, fillGeo);

        var lineGeo = new StreamGeometry();
        using (var ctx = lineGeo.Open())
        {
            ctx.BeginFigure(points[0], isFilled: false, isClosed: false);
            ctx.PolyLineTo(points[1..], isStroked: true, isSmoothJoin: true);
        }

        lineGeo.Freeze();
        dc.DrawGeometry(null, IsEqActive ? CurvePenActive : CurvePenMuted, lineGeo);
    }

    private void DrawHandles(DrawingContext dc, Rect plot, double dpi)
    {
        if (BaseBands.IsDefaultOrEmpty)
        {
            return;
        }

        for (var i = 0; i < BaseBands.Length; i++)
        {
            var band = BaseBands[i];
            var x = plot.X + EqCurveMath.FrequencyToX(band.FrequencyHz, plot.Width);
            var y = plot.Y + EqCurveMath.GainToY(band.GainDb, plot.Height);
            var active = i == _dragIndex || i == _hoverIndex;
            var radius = active ? 10.5 : 8.5;

            var fill = !band.Enabled ? BackgroundBrush : IsEqActive ? AccentFill : MutedFill;
            var pen = !band.Enabled ? DisabledRingPen : active ? HandleRingPen : null;
            dc.DrawEllipse(fill, pen, new Point(x, y), radius, radius);

            var numBrush = band.Enabled ? DarkText : LabelBrush;
            var text = MakeText((i + 1).ToString(CultureInfo.InvariantCulture), 9.5, numBrush, dpi);
            dc.DrawText(text, new Point(x - (text.Width * 0.5), y - (text.Height * 0.5)));
        }
    }

    private static void DrawReadout(DrawingContext dc, Rect plot, EqBand band, double dpi)
    {
        var text = MakeText(
            $"{EqCurveMath.FormatFrequency(band.FrequencyHz)}   {EqCurveMath.FormatGain(band.GainDb)}   Q {band.Q:0.00}",
            11.5,
            LightText,
            dpi);
        var x = plot.Left + 8;
        var y = plot.Top + 4;
        dc.DrawRoundedRectangle(PillBg, BorderPen, new Rect(x - 6, y - 2, text.Width + 12, text.Height + 4), 4, 4);
        dc.DrawText(text, new Point(x, y));
    }

    private static FormattedText MakeText(string text, double size, Brush brush, double dpi) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, UiTypeface, size, brush, dpi);

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
