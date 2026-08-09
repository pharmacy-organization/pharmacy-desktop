namespace Pharmacy.Core.Enums;

/// <summary>
/// Port of the web app's <c>App\Enums\SaleUnit</c> — how a sale line was
/// priced: by the whole pack, or by a single loose unit out of an opened one.
/// </summary>
public enum SaleUnit
{
    /// <summary>A whole pack (box / leaf).</summary>
    Pack,

    /// <summary>A single loose unit (tablet) sold from an opened pack.</summary>
    Unit,
}

public static class SaleUnits
{
    public const string Pack = "pack";

    public const string Unit = "unit";

    /// <summary>Whether this mode sells loose units rather than whole packs.</summary>
    public static bool IsLoose(string? mode) => mode == Unit;

    /// <summary>Short human label for receipts / order detail.</summary>
    public static string Label(string? mode) => IsLoose(mode) ? "per unit" : "pack";

    public static string Value(this SaleUnit unit) => unit switch
    {
        SaleUnit.Pack => Pack,
        SaleUnit.Unit => Unit,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
    };
}
