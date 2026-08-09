using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Data.Converters;
using Pharmacy.Desktop.ViewModels;

namespace Pharmacy.Desktop.Converters;

/// <summary>Wraps a list of role name strings as <see cref="RoleTag"/> so each can bind its own colour class.</summary>
public sealed class RoleTagsConverter : IValueConverter
{
    public static readonly RoleTagsConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is IEnumerable<string> names ? names.Select(n => new RoleTag(n)).ToList() : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
