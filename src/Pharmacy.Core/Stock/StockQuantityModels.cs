namespace Pharmacy.Core.Stock;

/// <summary>
/// One product row for the Add-quantities catalogue grid. Twin of
/// <c>ProductRepository::searchForPurchase()</c>'s row shape, plus the two
/// fields (<see cref="UnitsPerPack"/>, <see cref="AllowsLooseSale"/>) that
/// screen alone needs to decide whether typing a pack size turns loose
/// selling on.
/// </summary>
public sealed record StockQuantityProductOption(
    ulong Id,
    string? Code,
    string Name,
    string? Formula,
    string? Company,
    int Remaining,
    decimal CostPrice,
    decimal SellingPrice,
    /// <summary>Null when the product has never had a pack size set.</summary>
    int? UnitsPerPack,
    bool AllowsLooseSale)
{
    public string CodeDisplay => string.IsNullOrWhiteSpace(Code) ? "#" + Id : Code!;

    public string CompanyDisplay => string.IsNullOrWhiteSpace(Company) ? "—" : Company;

    public string FormulaDisplay => string.IsNullOrWhiteSpace(Formula) ? "—" : Formula;
}

/// <summary>One posted line. Port of <c>StoreStockQuantitiesRequest</c>'s <c>items.*</c> rules.</summary>
public sealed record StockQuantityLineInput(
    ulong ProductId,
    int Quantity,
    decimal CostPrice,
    decimal SellingPrice,
    decimal Tax,
    decimal Discount,
    /// <summary>Null falls back to the product's established pack size.</summary>
    int? UnitsPerPack);

/// <summary>Port of <c>StockQuantityService::store()</c>'s return shape.</summary>
public sealed record StockQuantityResult(
    int Batches,
    IReadOnlyList<string> LooseEnabled,
    IReadOnlyList<string> UppWarnings,
    bool Duplicate);

/// <summary>A store attempt: either the two checks <c>StoreStockQuantitiesRequest</c> makes failed, or it succeeded with a result.</summary>
public sealed record StockQuantityOutcome(SaveResult Result, StockQuantityResult? Data)
{
    public static StockQuantityOutcome Invalid(string field, string message) =>
        new(SaveResult.Invalid(field, message), null);

    public static StockQuantityOutcome Ok(StockQuantityResult data) => new(SaveResult.Ok(), data);
}
