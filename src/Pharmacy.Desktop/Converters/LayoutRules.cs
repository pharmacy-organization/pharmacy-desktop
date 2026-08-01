using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace Pharmacy.Desktop.Converters;

/// <summary>
/// Stand-ins for the CSS media queries in the ported stylesheets. Avalonia has
/// no @media, so a breakpoint becomes a converter over the container's width.
/// </summary>
public static class LayoutRules
{
    /// <summary>auth.css: <c>@media (max-width: 980px) { .trust-card { display: none } }</c></summary>
    public static readonly IValueConverter IsWideEnoughForTrustCard =
        new MinWidthConverter(980);

    private sealed class MinWidthConverter(double minimum) : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is double width && width >= minimum;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
