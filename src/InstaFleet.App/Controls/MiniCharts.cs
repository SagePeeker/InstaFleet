using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace InstaFleet.App.Controls;

public sealed record BarDatum(string Label, double Value, string? Tooltip = null);

public sealed record DonutSegment(string Label, double Value, Color Color);

/// <summary>
/// Ultra-lightweight native WPF vector bar chart with hover-free crisp rendering (no external chart package).
/// </summary>
public sealed class BarChartControl : FrameworkElement
{
    public static readonly DependencyProperty ItemsProperty = DependencyProperty.Register(
        nameof(Items), typeof(IReadOnlyList<BarDatum>), typeof(BarChartControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentStartColorProperty = DependencyProperty.Register(
        nameof(AccentStartColor), typeof(Color), typeof(BarChartControl),
        new FrameworkPropertyMetadata(Color.FromRgb(0x83, 0x3A, 0xB4), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentEndColorProperty = DependencyProperty.Register(
        nameof(AccentEndColor), typeof(Color), typeof(BarChartControl),
        new FrameworkPropertyMetadata(Color.FromRgb(0xE1, 0x30, 0x6C), FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<BarDatum>? Items
    {
        get => (IReadOnlyList<BarDatum>?)GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    public Color AccentStartColor
    {
        get => (Color)GetValue(AccentStartColorProperty);
        set => SetValue(AccentStartColorProperty, value);
    }

    public Color AccentEndColor
    {
        get => (Color)GetValue(AccentEndColorProperty);
        set => SetValue(AccentEndColorProperty, value);
    }

    private static readonly Typeface UiTypeface = new("Segoe UI");
    private static readonly Pen GridPen;
    private static readonly Brush LabelBrush;
    private static readonly Brush ValueBrush;

    static BarChartControl()
    {
        GridPen = new Pen(new SolidColorBrush(Color.FromRgb(0x23, 0x2B, 0x38)), 1);
        GridPen.Freeze();
        LabelBrush = new SolidColorBrush(Color.FromRgb(0x8B, 0x94, 0x9E));
        LabelBrush.Freeze();
        ValueBrush = new SolidColorBrush(Color.FromRgb(0xC9, 0xD1, 0xD9));
        ValueBrush.Freeze();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w < 40 || h < 40) return;

        var items = Items;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        if (items is null || items.Count == 0)
        {
            var empty = new FormattedText("No data yet", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, UiTypeface, 12, LabelBrush, dpi);
            dc.DrawText(empty, new Point((w - empty.Width) / 2, (h - empty.Height) / 2));
            return;
        }

        const double padLeft = 44;
        const double padRight = 10;
        const double padTop = 14;
        const double padBottom = 24;

        var chartW = w - padLeft - padRight;
        var chartH = h - padTop - padBottom;
        var maxVal = Math.Max(1.0, items.Max(i => i.Value));

        // 3 horizontal gridlines + compact Y labels
        for (var g = 0; g <= 2; g++)
        {
            var ratio = g / 2.0;
            var y = padTop + chartH * (1.0 - ratio);
            dc.DrawLine(GridPen, new Point(padLeft, y), new Point(w - padRight, y));
            var yText = new FormattedText(FormatCompact(maxVal * ratio), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, UiTypeface, 10, LabelBrush, dpi);
            dc.DrawText(yText, new Point(padLeft - yText.Width - 6, y - yText.Height / 2));
        }

        var slotW = chartW / items.Count;
        var barW = Math.Clamp(slotW * 0.56, 4, 34);
        var grad = new LinearGradientBrush(AccentStartColor, AccentEndColor, new Point(0, 1), new Point(0, 0));
        grad.Freeze();

        var step = items.Count > 10 ? 2 : 1;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var barH = Math.Max(2, (item.Value / maxVal) * chartH);
            var x = padLeft + i * slotW + (slotW - barW) / 2;
            var y = padTop + chartH - barH;
            dc.DrawRoundedRectangle(grad, null, new Rect(x, y, barW, barH), 3, 3);

            if (i % step == 0 || i == items.Count - 1)
            {
                var lbl = new FormattedText(item.Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, UiTypeface, 9.5, LabelBrush, dpi);
                dc.DrawText(lbl, new Point(x + barW / 2 - lbl.Width / 2, padTop + chartH + 6));
            }
        }
    }

    private static string FormatCompact(double v)
    {
        if (v >= 1_000_000) return $"{v / 1_000_000:0.#}M";
        if (v >= 1_000) return $"{v / 1_000:0.#}K";
        return $"{v:0}";
    }
}

/// <summary>
/// Crisp lightweight ring/donut chart for job status breakdown.
/// </summary>
public sealed class DonutChartControl : FrameworkElement
{
    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments), typeof(IReadOnlyList<DonutSegment>), typeof(DonutChartControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CenterTitleProperty = DependencyProperty.Register(
        nameof(CenterTitle), typeof(string), typeof(DonutChartControl),
        new FrameworkPropertyMetadata("0%", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CenterSubtitleProperty = DependencyProperty.Register(
        nameof(CenterSubtitle), typeof(string), typeof(DonutChartControl),
        new FrameworkPropertyMetadata("Done", FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<DonutSegment>? Segments
    {
        get => (IReadOnlyList<DonutSegment>?)GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    public string CenterTitle
    {
        get => (string)GetValue(CenterTitleProperty);
        set => SetValue(CenterTitleProperty, value);
    }

    public string CenterSubtitle
    {
        get => (string)GetValue(CenterSubtitleProperty);
        set => SetValue(CenterSubtitleProperty, value);
    }

    private static readonly Typeface UiTypeface = new("Segoe UI");
    private static readonly Brush TitleBrush;
    private static readonly Brush SubBrush;
    private static readonly Pen TrackPen;

    static DonutChartControl()
    {
        TitleBrush = new SolidColorBrush(Color.FromRgb(0xED, 0xF2, 0xF7));
        TitleBrush.Freeze();
        SubBrush = new SolidColorBrush(Color.FromRgb(0x8B, 0x94, 0x9E));
        SubBrush.Freeze();
        TrackPen = new Pen(new SolidColorBrush(Color.FromRgb(0x22, 0x2A, 0x36)), 14);
        TrackPen.Freeze();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size < 40) return;

        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = (size - 20) / 2;
        dc.DrawEllipse(null, TrackPen, center, radius, radius);

        var segs = Segments?.Where(s => s.Value > 0).ToList();
        var total = segs?.Sum(s => s.Value) ?? 0;
        if (segs is not null && total > 0)
        {
            var startAngle = -90.0;
            foreach (var seg in segs)
            {
                var sweep = seg.Value / total * 360.0;
                var pen = new Pen(new SolidColorBrush(seg.Color), 14) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat };
                pen.Freeze();
                if (sweep >= 359.5)
                {
                    dc.DrawEllipse(null, pen, center, radius, radius);
                }
                else
                {
                    DrawArc(dc, pen, center, radius, startAngle, sweep);
                }
                startAngle += sweep;
            }
        }

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var titleFt = new FormattedText(CenterTitle ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(UiTypeface.FontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 19, TitleBrush, dpi);
        var subFt = new FormattedText(CenterSubtitle ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, UiTypeface, 10.5, SubBrush, dpi);
        dc.DrawText(titleFt, new Point(center.X - titleFt.Width / 2, center.Y - titleFt.Height / 2 - 7));
        dc.DrawText(subFt, new Point(center.X - subFt.Width / 2, center.Y + 8));
    }

    private static void DrawArc(DrawingContext dc, Pen pen, Point center, double radius, double startAngleDeg, double sweepAngleDeg)
    {
        var startRad = startAngleDeg * Math.PI / 180.0;
        var endRad = (startAngleDeg + sweepAngleDeg) * Math.PI / 180.0;
        var p0 = new Point(center.X + radius * Math.Cos(startRad), center.Y + radius * Math.Sin(startRad));
        var p1 = new Point(center.X + radius * Math.Cos(endRad), center.Y + radius * Math.Sin(endRad));

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(p0, false, false);
            ctx.ArcTo(p1, new Size(radius, radius), 0, sweepAngleDeg > 180.0, SweepDirection.Clockwise, true, false);
        }
        geom.Freeze();
        dc.DrawGeometry(null, pen, geom);
    }
}

/// <summary>
/// Tiny inline sparkline for account detail cards.
/// </summary>
public sealed class SparklineControl : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double>), typeof(SparklineControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    private static readonly Pen LinePen;
    private static readonly Brush FillBrush;

    static SparklineControl()
    {
        LinePen = new Pen(new SolidColorBrush(Color.FromRgb(0xE1, 0x30, 0x6C)), 2);
        LinePen.Freeze();
        FillBrush = new SolidColorBrush(Color.FromArgb(0x2E, 0xE1, 0x30, 0x6C));
        FillBrush.Freeze();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var vals = Values;
        if (vals is null || vals.Count < 2 || ActualWidth < 16 || ActualHeight < 12) return;

        var min = vals.Min();
        var max = vals.Max();
        var span = Math.Max(1e-6, max - min);
        var w = ActualWidth - 4;
        var h = ActualHeight - 6;

        var area = new StreamGeometry();
        var line = new StreamGeometry();
        using (var ac = area.Open())
        using (var lc = line.Open())
        {
            for (var i = 0; i < vals.Count; i++)
            {
                var x = 2 + (double)i / (vals.Count - 1) * w;
                var y = 3 + h - ((vals[i] - min) / span) * h;
                var pt = new Point(x, y);
                if (i == 0)
                {
                    ac.BeginFigure(new Point(x, h + 3), true, true);
                    ac.LineTo(pt, true, false);
                    lc.BeginFigure(pt, false, false);
                }
                else
                {
                    ac.LineTo(pt, true, false);
                    lc.LineTo(pt, true, false);
                }
            }
            ac.LineTo(new Point(2 + w, h + 3), true, false);
        }
        area.Freeze();
        line.Freeze();
        dc.DrawGeometry(FillBrush, null, area);
        dc.DrawGeometry(null, LinePen, line);
    }
}
