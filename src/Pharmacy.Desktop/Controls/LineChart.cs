using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Pharmacy.Desktop.Controls;

/// <summary>
/// Filled, smoothed multi-series line chart — the desktop stand-in for the
/// Chart.js <c>type: 'line'</c> canvas on the web dashboard.
///
/// Hand-drawn rather than pulled from a charting package: the Avalonia 12
/// ecosystem has no maintained chart library yet (the same reason
/// <c>Controls/Icon</c> draws the SVGs by hand). Everything here is one
/// <see cref="Render"/> pass over <see cref="Series"/>.
///
/// The legend is deliberately NOT drawn here — it is an ItemsControl in the
/// view, so it themes and wraps like the rest of the UI.
/// </summary>
public class LineChart : Control
{
    /// <summary>Chart.js <c>tension: 0.4</c>, reproduced by <see cref="ControlPoints"/>.</summary>
    private const double Tension = 0.4;

    private const double PointRadius = 4;
    private const double StrokeThickness = 3;

    /// <summary>Room for the y-axis labels, the x-axis labels and the top point's halo.</summary>
    private const double PadLeft = 58;
    private const double PadRight = 10;
    private const double PadTop = 12;
    private const double PadBottom = 30;

    private const double AxisFontSize = 12;
    private const int GridLines = 5;

    private static readonly IBrush GridBrush = new SolidColorBrush(Color.Parse("#eef2f6"));
    private static readonly IBrush AxisTextBrush = new SolidColorBrush(Color.Parse("#94a3b8"));

    public static readonly StyledProperty<IReadOnlyList<ChartSeries>?> SeriesProperty =
        AvaloniaProperty.Register<LineChart, IReadOnlyList<ChartSeries>?>(nameof(Series));

    public static readonly StyledProperty<IReadOnlyList<string>?> LabelsProperty =
        AvaloniaProperty.Register<LineChart, IReadOnlyList<string>?>(nameof(Labels));

    static LineChart()
    {
        AffectsRender<LineChart>(SeriesProperty, LabelsProperty);
    }

    public IReadOnlyList<ChartSeries>? Series
    {
        get => GetValue(SeriesProperty);
        set => SetValue(SeriesProperty, value);
    }

    /// <summary>X-axis tick labels, one per point.</summary>
    public IReadOnlyList<string>? Labels
    {
        get => GetValue(LabelsProperty);
        set => SetValue(LabelsProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var series = Series?.Where(s => s.Values.Count > 0).ToList() ?? [];

        var plot = new Rect(
            PadLeft,
            PadTop,
            Math.Max(0, Bounds.Width - PadLeft - PadRight),
            Math.Max(0, Bounds.Height - PadTop - PadBottom));

        if (plot.Width <= 0 || plot.Height <= 0)
        {
            return;
        }

        // Chart.js `beginAtZero: true`, so the axis always starts at 0 and only
        // the top is chosen. A flat all-zero month must not divide by zero.
        var peak = series.SelectMany(s => s.Values).DefaultIfEmpty(0).Max();
        var step = NiceStep(peak / GridLines);
        var top = step * GridLines;

        DrawGrid(context, plot, step);
        DrawXLabels(context, plot, series);

        foreach (var s in series)
        {
            DrawSeries(context, plot, s, top);
        }
    }

    private void DrawGrid(DrawingContext context, Rect plot, double step)
    {
        var pen = new Pen(GridBrush, 1);

        for (var i = 0; i <= GridLines; i++)
        {
            var value = step * i;
            var y = plot.Bottom - (plot.Height * i / GridLines);

            context.DrawLine(pen, new Point(plot.Left, y), new Point(plot.Right, y));

            var text = Text(value.ToString("#,0", CultureInfo.CurrentCulture));
            context.DrawText(text, new Point(plot.Left - 10 - text.Width, y - (text.Height / 2)));
        }

        // CSS: `x: { grid: { display: false } }` — only the axis line stays.
        context.DrawLine(pen, new Point(plot.Left, plot.Top), new Point(plot.Left, plot.Bottom));
    }

    private void DrawXLabels(DrawingContext context, Rect plot, List<ChartSeries> series)
    {
        var labels = Labels;

        if (labels is null || labels.Count == 0)
        {
            return;
        }

        var count = series.Count > 0 ? series[0].Values.Count : labels.Count;

        for (var i = 0; i < labels.Count && i < count; i++)
        {
            var text = Text(labels[i]);
            var x = PointX(plot, i, count);
            context.DrawText(text, new Point(x - (text.Width / 2), plot.Bottom + 8));
        }
    }

    private static void DrawSeries(DrawingContext context, Rect plot, ChartSeries series, double top)
    {
        var points = series.Values
            .Select((v, i) => new Point(
                PointX(plot, i, series.Values.Count),
                plot.Bottom - (top <= 0 ? 0 : plot.Height * (v / top))))
            .ToList();

        var line = BuildSpline(points, close: false, plot);
        var area = BuildSpline(points, close: true, plot);

        // Chart.js `backgroundColor: color + '22'` — the same hue at 13% alpha.
        var fill = new SolidColorBrush(new Color(0x22, series.Color.R, series.Color.G, series.Color.B));
        var stroke = new SolidColorBrush(series.Color);

        context.DrawGeometry(fill, null, area);
        context.DrawGeometry(null, new Pen(stroke, StrokeThickness)
        {
            LineJoin = PenLineJoin.Round,
            LineCap = PenLineCap.Round,
        }, line);

        foreach (var point in points)
        {
            context.DrawEllipse(stroke, null, point, PointRadius, PointRadius);
        }
    }

    /// <summary>
    /// A single point would leave nothing to interpolate, so the geometry falls
    /// back to straight segments; with two or more it uses the cubic spline.
    /// </summary>
    private static StreamGeometry BuildSpline(List<Point> points, bool close, Rect plot)
    {
        var geometry = new StreamGeometry();

        if (points.Count == 0)
        {
            return geometry;
        }

        using var ctx = geometry.Open();

        ctx.BeginFigure(points[0], close);

        for (var i = 0; i < points.Count - 1; i++)
        {
            var (_, next) = ControlPoints(points, i);
            var (prev, _) = ControlPoints(points, i + 1);

            ctx.CubicBezierTo(next, prev, points[i + 1]);
        }

        if (close)
        {
            // Drop to the baseline and back so the area under the line fills.
            ctx.LineTo(new Point(points[^1].X, plot.Bottom));
            ctx.LineTo(new Point(points[0].X, plot.Bottom));
        }

        ctx.EndFigure(close);

        return geometry;
    }

    /// <summary>
    /// Chart.js's <c>splineCurve</c>: the control points around a vertex sit
    /// along the line joining its two neighbours, scaled by each neighbour's
    /// share of the total distance. Endpoints have no outer neighbour, so their
    /// control point collapses onto the vertex — which is what makes a
    /// Chart.js line leave and enter the frame flat.
    /// </summary>
    private static (Point Previous, Point Next) ControlPoints(List<Point> points, int index)
    {
        var current = points[index];

        if (index == 0 || index == points.Count - 1)
        {
            return (current, current);
        }

        var before = points[index - 1];
        var after = points[index + 1];

        var d01 = Distance(before, current);
        var d12 = Distance(current, after);
        var total = d01 + d12;

        if (total <= 0)
        {
            return (current, current);
        }

        var fa = Tension * d01 / total;
        var fb = Tension * d12 / total;

        var dx = after.X - before.X;
        var dy = after.Y - before.Y;

        return (
            new Point(current.X - (dx * fa), current.Y - (dy * fa)),
            new Point(current.X + (dx * fb), current.Y + (dy * fb)));
    }

    private static double Distance(Point a, Point b)
        => Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));

    /// <summary>
    /// Chart.js category scale: points sit on the axis edges, not inset, so a
    /// six-month series spans the full plot width.
    /// </summary>
    private static double PointX(Rect plot, int index, int count)
        => count <= 1
            ? plot.Left + (plot.Width / 2)
            : plot.Left + (plot.Width * index / (count - 1));

    /// <summary>Rounds a raw step up to the next 1 / 2 / 5 × 10^n, as Chart.js ticks do.</summary>
    private static double NiceStep(double raw)
    {
        if (raw <= 0)
        {
            return 1;
        }

        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var normalised = raw / magnitude;

        var stepped = normalised switch
        {
            <= 1 => 1,
            <= 2 => 2,
            <= 5 => 5,
            _ => 10,
        };

        return stepped * magnitude;
    }

    private FormattedText Text(string value) => new(
        value,
        CultureInfo.CurrentCulture,
        FlowDirection.LeftToRight,
        new Typeface(TextElement.GetFontFamily(this)),
        AxisFontSize,
        AxisTextBrush);
}
