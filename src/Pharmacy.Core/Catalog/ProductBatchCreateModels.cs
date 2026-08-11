namespace Pharmacy.Core.Catalog;

/// <summary>
/// One row of the "add many products" create screen — a product with at most
/// one starting quantity batch. Twin of a <c>products[i]</c> row in
/// <c>StoreProductRequest</c>; there is no image field here because the web
/// create form does not render one either (only the edit form does).
/// </summary>
public sealed record NewProductInput(
    string Name,
    string? Code,
    ulong? CompanyId,
    ulong? FormulaId,
    uint? LowStockThreshold,
    int? Quantity,
    decimal? CostPrice,
    decimal? RetailPrice,
    DateOnly? ExpiryDate,
    bool AllowsLooseSale,
    int? UnitsPerPack);
