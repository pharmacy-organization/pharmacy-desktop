using System;
using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Pharmacy.Desktop.Converters;

/// <summary>
/// Resolves an icon key (e.g. "IconProducts") to the StreamGeometry of that
/// name in Theme/Icons.axaml. Lets view models name an icon with a plain
/// string instead of holding an Avalonia Geometry.
/// </summary>
public sealed class IconKeyConverter : IValueConverter
{
    public static readonly IconKeyConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string key || string.IsNullOrEmpty(key))
        {
            return null;
        }

        var app = Application.Current;

        if (app is null)
        {
            return null;
        }

        return app.Resources.TryGetResource(key, app.ActualThemeVariant, out var resource)
            && resource is Geometry geometry
                ? geometry
                : null;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
