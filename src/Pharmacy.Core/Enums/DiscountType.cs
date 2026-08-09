using Pharmacy.Core;

namespace Pharmacy.Core.Enums;

/// <summary>Port of the web app's <c>App\Enums\DiscountType</c>.</summary>
public enum DiscountType
{
    Fixed,
    Percent,
}

public static class DiscountTypes
{
    public const string Fixed = "fixed";

    public const string Percent = "percent";

    public static readonly IReadOnlyList<DiscountType> All = [DiscountType.Fixed, DiscountType.Percent];

    public static string Value(this DiscountType type) => type switch
    {
        DiscountType.Fixed => Fixed,
        DiscountType.Percent => Percent,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    public static DiscountType Parse(string value) => value switch
    {
        Percent => DiscountType.Percent,
        _ => DiscountType.Fixed,
    };

    public static string Label(this DiscountType type) => type switch
    {
        DiscountType.Fixed => "Fixed",
        DiscountType.Percent => "Percent",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    /// <summary>Apply this discount type to a subtotal, returning the discount amount.</summary>
    public static decimal AmountOf(this DiscountType type, decimal subtotal, decimal value)
    {
        var amount = type == DiscountType.Percent ? subtotal * (value / 100m) : value;

        return Money.Round(Math.Max(0, Math.Min(amount, subtotal)));
    }
}
