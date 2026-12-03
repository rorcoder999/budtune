using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using BudTune.Audio.Dsp;
using BudTune.Audio.Model;

namespace BudTune.App.Controls;

/// <summary>
/// Frequency-response graph with draggable band handles.
/// Drag a handle to move frequency and gain, use the mouse wheel over it to change Q, double-click empty space to add a band.
/// </summary>
public sealed class EqGraph : FrameworkElement
{
    public const double MinHz = 20, MaxHz = 20000, RangeDb = 24, HandleRadius = 7;

    private static readonly Brush GridBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x2A, 0x31, 0x3A)));
    private static readonly Brush LabelBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x8B, 0x95, 0xA1)));
    private static readonly Brush CurveFill = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0x14, 0xB8, 0xA6)));
    private static readonly Pen GridPen = FreezePen(new Pen(GridBrush, 1));
    private static readonly Pen ZeroPen = FreezePen(new Pen(LabelBrush, 1));
    private static readonly Pen CurvePen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(0x14, 0xB8, 0xA6)), 2.2));
    private static readonly Pen BandPen = FreezePen(new Pen(new SolidColorBrush(Color.FromArgb(0x70, 0xE6, 0xE9, 0xED)), 1) { DashStyle = DashStyles.Dash });
    private static readonly Pen HandlePen = FreezePen(new Pen(Brushes.White, 1.5));
    private static readonly Typeface Face = new("Segoe UI");

    public static readonly DependencyProperty BandsProperty = DependencyProperty.Register(
        nameof(Bands), typeof(IReadOnlyList<EqBand>), typeof(EqGraph),
        new FrameworkPropertyMetadata(Array.Empty<EqBand>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SelectedIndexProperty = DependencyProperty.Register(
        nameof(SelectedIndex), typeof(int), typeof(EqGraph),
        new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty OverlayProperty = DependencyProperty.Register(
        nameof(Overlay), typeof(IReadOnlyList<(double Hz, double Db)>), typeof(EqGraph),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<EqBand> Bands { get => (IReadOnlyList<EqBand>)GetValue(BandsProperty); set => SetValue(BandsProperty, value); }
    public int SelectedIndex { get => (int)GetValue(SelectedIndexProperty); set => SetValue(SelectedIndexProperty, value); }

    /// <summary>Optional extra curve (e.g. headphone correction) added to the drawn response.</summary>
    public IReadOnlyList<(double Hz, double Db)>? Overlay { get => (IReadOnlyList<(double Hz, double Db)>?)GetValue(OverlayProperty); set => SetValue(OverlayProperty, value); }

    /// <summary>Raised while dragging or wheeling: (index, new band).</summary>
    public event Action<int, EqBand>? BandEdited;

    /// <summary>Raised on double-click in empty space: (frequency Hz, gain dB).</summary>
    public event Action<double, double>? AddRequested;

    public event Action<int>? SelectionRequested;

    private int _drag = -1;

    public EqGraph()
    {
        Focusable = true;
        ClipToBounds = true;
        MinHeight = 200;
    }

    private Rect Plot => new(40, 8, Math.Max(10, ActualWidth - 48), Math.Max(10, ActualHeight - 30));

    public double XOf(double hz) => Plot.Left + Plot.Width * Math.Log(hz / MinHz) / Math.Log(MaxHz / MinHz);
    public double YOf(double db) => Plot.Top + Plot.Height * (RangeDb - Math.Clamp(db, -RangeDb * 1.5, RangeDb * 1.5)) / (2 * RangeDb);
    public double HzAt(double x) => Math.Clamp(MinHz * Math.Pow(MaxHz / MinHz, (x - Plot.Left) / Plot.Width), MinHz, MaxHz);
    public double DbAt(double y) => Math.Clamp(RangeDb - (y - Plot.Top) / Plot.Height * 2 * RangeDb, -RangeDb, RangeDb);

    private Point HandleOf(EqBand b) => new(XOf(b.FreqHz), YOf(b.Type.HasGain() ? b.GainDb : 0));

    protected override void OnRender(DrawingContext dc)
    {
        var p = Plot;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        foreach (var hz in new double[] { 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000 })
        {
            var x = XOf(hz);
            dc.DrawLine(GridPen, new Point(x, p.Top), new Point(x, p.Bottom));
            var label = hz >= 1000 ? $"{hz / 1000:0.#}k" : hz.ToString(CultureInfo.InvariantCulture);
            var t = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 10, LabelBrush, dpi);
            dc.DrawText(t, new Point(Math.Min(x - t.Width / 2, p.Right - t.Width), p.Bottom + 5));
        }
        for (var db = -RangeDb; db <= RangeDb; db += 6)
        {
            var y = YOf(db);
            dc.DrawLine(db == 0 ? ZeroPen : GridPen, new Point(p.Left, y), new Point(p.Right, y));
            var t = new FormattedText($"{db:+0;-0;0}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 10, LabelBrush, dpi);
            dc.DrawText(t, new Point(p.Left - t.Width - 6, y - t.Height / 2));
        }

        var bands = Bands;
        if (SelectedIndex >= 0 && SelectedIndex < bands.Count)
            DrawCurve(dc, ResponseCurve.Sum(new[] { bands[SelectedIndex] }), BandPen, null);
        DrawCurve(dc, ResponseCurve.Sum(bands, Overlay), CurvePen, CurveFill);

        for (var i = 0; i < bands.Count; i++)
        {
            var h = HandleOf(bands[i]);
            var fill = i == SelectedIndex ? (Brush)CurvePen.Brush : bands[i].Enabled ? Brushes.DimGray : Brushes.Transparent;
            dc.DrawEllipse(fill, HandlePen, h, HandleRadius, HandleRadius);
            var t = new FormattedText((i + 1).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Face, 9, Brushes.White, dpi);
            dc.DrawText(t, new Point(h.X - t.Width / 2, h.Y - HandleRadius - t.Height - 1));
        }
    }

    private void DrawCurve(DrawingContext dc, double[] db, Pen pen, Brush? fill)
    {
        var f = ResponseCurve.Frequencies;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(XOf(f[0]), YOf(fill is null ? db[0] : 0)), fill is not null, false);
            if (fill is not null) ctx.LineTo(new Point(XOf(f[0]), YOf(db[0])), true, false);
            for (var i = 1; i < f.Length; i++) ctx.LineTo(new Point(XOf(f[i]), YOf(db[i])), true, true);
            if (fill is not null) ctx.LineTo(new Point(XOf(f[^1]), YOf(0)), true, false);
        }
        geo.Freeze();
        if (fill is not null) dc.DrawGeometry(fill, null, geo);
        dc.DrawGeometry(null, pen, Outline(db));
    }

    // The curve itself, without the fill polygon's closing edges.
    private StreamGeometry Outline(double[] db)
    {
        var f = ResponseCurve.Frequencies;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(XOf(f[0]), YOf(db[0])), false, false);
            for (var i = 1; i < f.Length; i++) ctx.LineTo(new Point(XOf(f[i]), YOf(db[i])), true, true);
        }
        geo.Freeze();
        return geo;
    }

    private int HitTest(Point pt)
    {
        var bands = Bands;
        for (var i = bands.Count - 1; i >= 0; i--)
            if ((HandleOf(bands[i]) - pt).Length <= HandleRadius + 3) return i;
        return -1;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        var pt = e.GetPosition(this);
        var hit = HitTest(pt);
        if (e.ClickCount == 2 && hit < 0)
        {
            AddRequested?.Invoke(Math.Round(HzAt(pt.X)), Math.Round(DbAt(pt.Y) * 2) / 2);
            return;
        }
        if (hit >= 0)
        {
            SelectionRequested?.Invoke(hit);
            _drag = hit;
            CaptureMouse();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var pt = e.GetPosition(this);
        Cursor = _drag >= 0 || HitTest(pt) >= 0 ? Cursors.Hand : Cursors.Arrow;
        if (_drag < 0 || _drag >= Bands.Count) return;
        var b = Bands[_drag];
        var hz = Math.Round(HzAt(pt.X));
        var gain = b.Type.HasGain() ? Math.Round(DbAt(pt.Y) * 10) / 10 : b.GainDb;
        BandEdited?.Invoke(_drag, b with { FreqHz = hz, GainDb = gain });
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _drag = -1;
        ReleaseMouseCapture();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var i = HitTest(e.GetPosition(this));
        if (i < 0 && SelectedIndex >= 0 && SelectedIndex < Bands.Count) i = SelectedIndex;
        if (i < 0) return;
        var b = Bands[i];
        var q = Math.Clamp(b.Q * (e.Delta > 0 ? 1.1 : 1 / 1.1), 0.1, 20);
        BandEdited?.Invoke(i, b with { Q = Math.Round(q, 2) });
        e.Handled = true;
    }

    private static Brush Freeze(Brush b) { b.Freeze(); return b; }
    private static Pen FreezePen(Pen p) { p.Freeze(); return p; }
}
