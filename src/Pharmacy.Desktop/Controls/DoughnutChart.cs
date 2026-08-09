using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Pharmacy.Desktop.Controls;

/// <summary>
/// Ring chart — the desktop stand-in for the Chart.js
/// <c>type: 'doughnut', cutout: '62%'</c> canvas on the web dashboard.
/// Hand-drawn for the same reason as <see cref="LineChart"/>.
///
/// The legend lives in the view as an ItemsControl, not in this control.
/// </summary>
public class DoughnutChart : Control
{
    /// <summary>Chart.js <c>cutout: '62%'</c> — the hole as a fraction of the outer radius.</summary>
    private const double Cutout = 0.62;

    /// <summary>Chart.js starts the first arc at twelve o'clock and sweeps clockwise.</summary>
    private const double StartAngle = -90;

    private static readonly IBrush EmptyTrackBrush = new SolidColorBrush(Color.Parse("#eef2f6"));

    public static readonly StyledProperty<IReadOnlyList<ChartSlice>?> SlicesProperty =
        AvaloniaProperty.Register<DoughnutChart, IReadOnlyList<ChartSlice>?>(nameof(Slices));

    static DoughnutChart()
    {
        AffectsRender<DoughnutChart>(SlicesProperty);
    }

    public IReadOnlyList<ChartSlice>? Slices
    {
        get => GetValue(SlicesProperty);
        set => SetValue(SlicesProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var centre = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var outer = Math.Min(Bounds.Width, Bounds.Height) / 2;

        if (outer <= 0)
        {
            return;
        }

        var inner = outer * Cutout;
        var slices = Slices?.Where(s => s.Value > 0).ToList() ?? [];
        var total = slices.Sum(s => s.Value);

        // With no stock at all the web app charts a single zero-valued slice,
        // which Chart.js draws as nothing — an empty white box. A flat grey
        // track reads as "no data" instead of "broken", which is the one
        // deliberate deviation from the web rendering here.
        if (total <= 0)
        {
            context.DrawGeometry(EmptyTrackBrush, null, Ring(centre, outer, inner));
            return;
        }

        if (slices.Count == 1)
        {
            context.DrawGeometry(new SolidColorBrush(slices[0].Color), null, Ring(centre, outer, inner));
            return;
        }

        var angle = StartAngle;

        foreach (var slice in slices)
        {
            var sweep = 360 * slice.Value / total;

            context.DrawGeometry(
                new SolidColorBrush(slice.Color),
                null,
                Segment(centre, outer, inner, angle, sweep));

            angle += sweep;
        }
    }

    /// <summary>
    /// A closed annulus, built as two circles with an even-odd fill so the
    /// inner one punches the hole. Used when a single slice owns the whole
    /// ring, because a 360° <c>ArcTo</c> collapses to a zero-length arc.
    /// </summary>
    private static Geometry Ring(Point centre, double outer, double inner)
    {
        var group = new GeometryGroup { FillRule = FillRule.EvenOdd };
        group.Children.Add(new EllipseGeometry(Circle(centre, outer)));
        group.Children.Add(new EllipseGeometry(Circle(centre, inner)));

        return group;
    }

    private static Rect Circle(Point centre, double radius)
        => new(centre.X - radius, centre.Y - radius, radius * 2, radius * 2);

    /// <summary>One arc: out along the start edge, round the rim, back down the end edge.</summary>
    private static Geometry Segment(Point centre, double outer, double inner, double start, double sweep)
    {
        var end = start + sweep;
        var large = sweep > 180;

        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();

        ctx.BeginFigure(Polar(centre, outer, start), isFilled: true);
        ctx.ArcTo(Polar(centre, outer, end), new Size(outer, outer), 0, large, SweepDirection.Clockwise);
        ctx.LineTo(Polar(centre, inner, end));
        ctx.ArcTo(Polar(centre, inner, start), new Size(inner, inner), 0, large, SweepDirection.CounterClockwise);
        ctx.EndFigure(isClosed: true);

        return geometry;
    }

    private static Point Polar(Point centre, double radius, double degrees)
    {
        var radians = degrees * Math.PI / 180;

        return new Point(
            centre.X + (radius * Math.Cos(radians)),
            centre.Y + (radius * Math.Sin(radians)));
    }
}
