using System.Globalization;

namespace Pharmacy.Core.Stock;

/// <summary>
/// One row of the invoices listing. A stock invoice is a name over a group of
/// quantity batches — everything saved together in one "Add quantities" pass.
/// It carries no money of its own; the batches under it do.
/// </summary>
public sealed record StockInvoiceRow(ulong Id, string Name, int ProductCount, DateTime? CreatedAt)
{
    /// <summary>The listing's date format: <c>d M Y, g:i A</c>.</summary>
    public string CreatedDisplay => CreatedAt?.ToString("dd MMM yyyy, h:mm tt", CultureInfo.InvariantCulture) ?? "—";
}

/// <summary>
/// One batch under an invoice, as the detail table shows it.
/// </summary>
/// <param name="Tax">Cost-side tax rate, a percentage.</param>
/// <param name="Discount">Cost-side discount rate, a percentage.</param>
public sealed record StockInvoiceLine(
    string ProductName,
    int Quantity,
    decimal CostPrice,
    decimal Tax,
    decimal Discount,
    decimal RetailPrice)
{
    /// <summary>
    /// What the batch cost in total. Deliberately <c>cost_price × quantity</c>
    /// and not the stored <c>cost_amount</c>: that is what the Blade view sums,
    /// and the two can differ once the Add-quantities builder has applied its
    /// tax/discount rates.
    /// </summary>
    public decimal CostTotal => Money.Round(CostPrice * Quantity);

    /// <summary>Rates print without trailing zeros — "5%" not "5.00%".</summary>
    public string TaxDisplay => Percent(Tax);

    public string DiscountDisplay => Percent(Discount);

    private static string Percent(decimal value) =>
        value.ToString("0.##", CultureInfo.InvariantCulture) + "%";
}

/// <summary>An invoice with the batches grouped under it — what the show screen loads.</summary>
public sealed record StockInvoiceDetail(StockInvoiceRow Invoice, IReadOnlyList<StockInvoiceLine> Lines)
{
    public decimal CostTotal => Money.Round(Lines.Sum(l => l.CostTotal));
}
