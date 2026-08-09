using System.Collections.Generic;
using Avalonia.Media;

namespace Pharmacy.Desktop.Controls;

/// <summary>
/// One line on <see cref="LineChart"/> — the desktop twin of a Chart.js
/// dataset. <see cref="Brush"/> exists so the XAML legend can bind a swatch
/// without a converter.
/// </summary>
public sealed class ChartSeries
{
    public required string Label { get; init; }

    public required Color Color { get; init; }

    /// <summary>
    /// Plot values. Money arrives as <c>decimal</c> and is converted here
    /// because these are pixel coordinates, not amounts — never convert the
    /// other way and let a chart value flow back into a total.
    /// </summary>
    public required IReadOnlyList<double> Values { get; init; }

    public IBrush Brush => new SolidColorBrush(Color);
}

/// <summary>One arc of <see cref="DoughnutChart"/>.</summary>
public sealed class ChartSlice
{
    public required string Label { get; init; }

    public required Color Color { get; init; }

    public required double Value { get; init; }

    public IBrush Brush => new SolidColorBrush(Color);

    /// <summary>
    /// Legend text. Chart.js shows the bare label and puts the number in a
    /// hover tooltip; there are no tooltips here yet, so the count rides along
    /// in the legend instead.
    /// </summary>
    public string LegendText => $"{Label} — {Value:#,0}";
}
