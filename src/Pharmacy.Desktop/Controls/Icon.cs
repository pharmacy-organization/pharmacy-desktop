using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Pharmacy.Desktop.Controls;

/// <summary>
/// Renders one of the geometries in Theme/Icons.axaml the way the web app's
/// inline SVGs render: stroked, not filled, round caps and joins.
///
/// Every geometry is authored in the SVG 24x24 viewBox, so the control scales
/// the drawing to its own bounds — which scales the stroke with it, exactly as
/// a browser scales an SVG. Set Width/Height; do not set StrokeThickness to
/// compensate for size.
/// </summary>
public class Icon : Control
{
    /// <summary>The coordinate space every icon geometry is authored in.</summary>
    private const double ViewBox = 24d;

    public static readonly StyledProperty<Geometry?> DataProperty =
        AvaloniaProperty.Register<Icon, Geometry?>(nameof(Data));

    /// <summary>Inherited so a parent (a nav link, a button) tints its icon by setting Foreground.</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        AvaloniaProperty.Register<Icon, IBrush?>(nameof(Foreground), inherits: true);

    /// <summary>In viewBox units, matching the SVG's stroke-width attribute.</summary>
    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<Icon, double>(nameof(StrokeThickness), 2d);

    static Icon()
    {
        AffectsRender<Icon>(DataProperty, ForegroundProperty, StrokeThicknessProperty);
    }

    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Data is null || Foreground is null)
        {
            return;
        }

        var scale = Math.Min(Bounds.Width, Bounds.Height) / ViewBox;

        if (scale <= 0)
        {
            return;
        }

        var pen = new Pen(Foreground, StrokeThickness)
        {
            LineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };

        using var _ = context.PushTransform(Matrix.CreateScale(scale, scale));
        context.DrawGeometry(null, pen, Data);
    }
}
