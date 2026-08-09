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
/// Grouped bar chart — the desktop stand-in for the Chart.js
/// <c>type: 'bar'</c> canvas on the inventory report.
///
/// Hand-drawn for the same reason <see cref="LineChart"/> is: Avalonia 12 has
/// no maintained charting package. It reuses that control's conventions —
/// <see cref="ChartSeries"/> for the data, the same axis padding, grid colour
/// and nice-step tick rounding — so the two charts sit together without
/// looking like they came from different toolkits.
///
/// The legend is deliberately NOT drawn here; it is an ItemsControl in the
/// view, so it themes and wraps like the rest of the UI.
/// </summary>
public class BarChart : Control
{
    /// <summary>Chart.js <c>borderRadius: 4</c>.</summary>
    private const double CornerRadius = 4;

    /// <summary>Share of a category slot the bars occupy; the rest is the gap between groups.</summary>
    private const double GroupFill = 0.7;

    /// <summary>Gap between the bars within one group, as a share of a bar's width.</summary>
    private const double BarGap = 0.1;

    private const double PadLeft = 58;
    private const double PadRight = 10;
    private const double PadTop = 12;
    private const double PadBottom = 30;

    private const double AxisFontSize = 12;
    private const int GridLines = 5;

    private static readonly IBrush GridBrush = new SolidColorBrush(Color.Parse("#eef2f6"));
    private static readonly IBrush AxisTextBrush = new SolidColorBrush(Color.Parse("#94a3b8"));

    public static readonly StyledProperty<IReadOnlyList<ChartSeries>?> SeriesProperty =
        AvaloniaProperty.Register<BarChart, IReadOnlyList<ChartSeries>?>(nameof(Series));

    public static readonly StyledProperty<IReadOnlyList<string>?> LabelsProperty =
        AvaloniaProperty.Register<BarChart, IReadOnlyList<string>?>(nameof(Labels));

    static BarChart()
    {
        AffectsRender<BarChart>(SeriesProperty, LabelsProperty);
    }

    public IReadOnlyList<ChartSeries>? Series
    {
        get => GetValue(SeriesProperty);
        set => SetValue(SeriesProperty, value);
    }

    /// <summary>X-axis tick labels, one per category.</summary>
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

        // Chart.js `beginAtZero: true`: the axis starts at 0 and only the top
        // is chosen. An all-zero window must not divide by zero.
        var peak = series.SelectMany(s => s.Values).DefaultIfEmpty(0).Max();
        var step = NiceStep(peak / GridLines);
        var top = step * GridLines;

        DrawGrid(context, plot, step);

        var categories = series.Count == 0 ? 0 : series.Max(s => s.Values.Count);

        DrawXLabels(context, plot, categories);
        DrawBars(context, plot, series, categories, top);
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

    private void DrawXLabels(DrawingContext context, Rect plot, int categories)
    {
        var labels = Labels;

        if (labels is null || categories == 0)
        {
            return;
        }

        var slot = plot.Width / categories;

        for (var i = 0; i < labels.Count && i < categories; i++)
        {
            var text = Text(labels[i]);
            var centre = plot.Left + (slot * i) + (slot / 2);

            // Twelve month labels in a narrow panel would overlap; the ones
            // that do not fit their slot are dropped rather than drawn on top
            // of each other. Chart.js does the same with autoSkip.
            if (text.Width > slot)
            {
                if (i % 2 != 0)
                {
                    continue;
                }
            }

            context.DrawText(text, new Point(centre - (text.Width / 2), plot.Bottom + 8));
        }
    }

    /// <summary>
    /// A bar chart's category scale insets its slots — unlike the line chart,
    /// whose points sit on the axis edges — so each category owns an equal
    /// slice of the plot and its series share that slice side by side.
    /// </summary>
    private static void DrawBars(
        DrawingContext context,
        Rect plot,
        List<ChartSeries> series,
        int categories,
        double top)
    {
        if (categories == 0 || series.Count == 0 || top <= 0)
        {
            return;
        }

        var slot = plot.Width / categories;
        var groupWidth = slot * GroupFill;
        var barWidth = groupWidth / (series.Count + ((series.Count - 1) * BarGap));
        var barStep = barWidth * (1 + BarGap);

        for (var c = 0; c < categories; c++)
        {
            var groupLeft = plot.Left + (slot * c) + ((slot - groupWidth) / 2);

            for (var s = 0; s < series.Count; s++)
            {
                var values = series[s].Values;

                if (c >= values.Count)
                {
                    continue;
                }

                var value = Math.Max(0, values[c]);
                var height = plot.Height * (value / top);

                if (height <= 0)
                {
                    continue;
                }

                var rect = new Rect(
                    groupLeft + (barStep * s),
                    plot.Bottom - height,
                    barWidth,
                    height);

                // A bar shorter than its own corner radius would render as a
                // lozenge, so the radius is capped at half the bar height.
                var radius = Math.Min(CornerRadius, height / 2);

                context.DrawRectangle(
                    new SolidColorBrush(series[s].Color),
                    null,
                    new RoundedRect(rect, radius, radius, 0, 0));
            }
        }
    }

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
