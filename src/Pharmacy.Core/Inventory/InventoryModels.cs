using System.Globalization;

namespace Pharmacy.Core.Inventory;

/// <summary>Pieces received in a window, with what they cost.</summary>
public sealed record ReceivedTotals(int Pieces, decimal Value);

/// <summary>Pieces sold (gross, before returns) in a window, with the revenue taken.</summary>
public sealed record SoldTotals(int Pieces, decimal Revenue);

/// <summary>Stock totals across every batch of every live product.</summary>
public sealed record StockTotals(
    int PacksIn,
    int Remaining,
    int Sold,
    decimal StockValue,
    decimal RetailValue);

/// <summary>How many products are out of stock, and how many are low.</summary>
public sealed record StockLevels(int Out, int Low);

/// <summary>
/// One month of the movement statement, all quantities in pieces:
/// <c>opening + received − sold + returned = closing</c>.
/// </summary>
public sealed record MovementMonth(
    string Month,
    int Opening,
    int Received,
    decimal InValue,
    int Sold,
    decimal SoldValue,
    int Returned,
    int Closing);

/// <summary>Percent change against the previous comparable period.</summary>
public sealed record Delta(double Percent)
{
    public bool Up => Percent >= 0;

    /// <summary>The web prints one decimal with an explicit sign: "+12.5%".</summary>
    public string Label =>
        (Up ? "+" : string.Empty) + Percent.ToString("0.0", CultureInfo.InvariantCulture) + "%";

    /// <summary>
    /// Port of <c>InventoryService::delta()</c>: no previous figure to divide
    /// by means 100% when there is something now and 0% when there is not.
    /// </summary>
    public static Delta Between(double current, double previous) => new(
        previous == 0
            ? current > 0 ? 100.0 : 0.0
            : (current - previous) / Math.Abs(previous) * 100);
}

/// <summary>One comparison card: this period against the last.</summary>
public sealed record ComparisonCard(int Pieces, decimal Value, int Previous, Delta Delta);

/// <summary>The two comparison cards — stock received and stock sold.</summary>
public sealed record PeriodComparison(ComparisonCard In, ComparisonCard Sold);

/// <summary>
/// The headline figures. Remaining, stock value and the level counts are
/// always live; stock-in and sold follow the selected period when there is one.
/// </summary>
/// <param name="Periodable">
/// False for the all-time view, where the stock-in and sold cards show
/// lifetime pack totals rather than pieces in a window — the cards relabel
/// themselves accordingly.
/// </param>
public sealed record InventorySummary(
    int Products,
    int PacksIn,
    int Remaining,
    int Sold,
    decimal StockValue,
    decimal RetailValue,
    int Low,
    int Out,
    int LowThreshold,
    bool Periodable);

/// <summary>
/// One row of the per-product rollup.
///
/// The units shift with the view, exactly as on the web: all-time counts
/// <see cref="PacksIn"/>/<see cref="Sold"/>/<see cref="Remaining"/> in packs
/// straight off the batch table, while a windowed view counts received and
/// sold in <b>pieces</b> and reports remaining as live pieces. Do not add the
/// two together.
/// </summary>
public sealed record InventoryRow(
    ulong ProductId,
    string Name,
    string Category,
    int PacksIn,
    int Remaining,
    int Sold,
    decimal StockValue);
