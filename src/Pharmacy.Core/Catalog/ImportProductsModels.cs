namespace Pharmacy.Core.Catalog;

/// <summary>
/// One parsed spreadsheet row, heading-mapped like the web's
/// <c>WithHeadingRow</c> ("Product Code" → <c>product_code</c>, …).
/// <see cref="Amount"/>/<see cref="CostAmount"/> are read straight off the
/// sheet rather than derived from price × quantity — that mirrors
/// <c>ImportProductsService::importRow</c> exactly, even though every other
/// stock-writing path in the app computes them.
/// </summary>
public sealed record ImportRow(
    string Code,
    string Name,
    string? Formula,
    int Quantity,
    decimal RetailPrice,
    decimal CostPrice,
    decimal Amount,
    decimal CostAmount,
    ulong? CategoryId,
    ulong? CompanyId,
    int? LowStockThreshold,
    DateOnly? ExpiryDate);

/// <summary>One row the importer gave up on. <see cref="Row"/> is the spreadsheet row number (heading is row 1).</summary>
public sealed record ImportSkip(int Row, string Code, string Name, string Reason);

/// <summary>One product the run stocked, new ones sorted first — port of <c>ProductsImport::imported()</c>'s ordering.</summary>
public sealed record ImportStocked(string Code, string Name, int Quantity, bool Created)
{
    public string CodeDisplay => Code.Length == 0 ? "—" : Code;
}

/// <summary>The whole run's outcome — what the import screen reports.</summary>
public sealed record ImportSummary(
    int Created,
    int Batched,
    int Skipped,
    IReadOnlyList<ImportSkip> Skips,
    IReadOnlyList<ImportStocked> Stocked);
