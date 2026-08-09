using System.Globalization;

namespace Pharmacy.Core.Purchases;

/// <summary>One row of the purchase-invoices listing.</summary>
public sealed record PurchaseInvoiceRow(
    ulong Id,
    string Reference,
    string? SupplierName,
    int ItemCount,
    decimal Total,
    DateTime? StockSavedAt,
    DateTime? CreatedAt)
{
    public string SupplierDisplay => string.IsNullOrWhiteSpace(SupplierName) ? "—" : SupplierName;

    public string TotalDisplay => "Rs " + Total.ToString("N2", CultureInfo.InvariantCulture);

    public string CreatedDisplay => CreatedAt?.ToString("dd MMM yyyy", CultureInfo.InvariantCulture) ?? "—";

    public bool StockSaved => StockSavedAt is not null;
}

/// <summary>One line item under an invoice, as the edit screen shows it.</summary>
public sealed record PurchaseInvoiceItemRow(
    ulong Id,
    ulong? ProductId,
    string ProductName,
    int Quantity,
    decimal CostPrice,
    decimal SellingPrice,
    int? UnitsPerPack,
    decimal LineTotal);

/// <summary>An invoice with its items — what the edit/detail screen loads.</summary>
public sealed record PurchaseInvoiceDetail(
    ulong Id,
    string Reference,
    ulong? SupplierId,
    string? SupplierName,
    ulong? CompanyId,
    string? CompanyName,
    decimal Subtotal,
    decimal Total,
    DateTime? StockSavedAt,
    DateTime? CreatedAt,
    IReadOnlyList<PurchaseInvoiceItemRow> Items)
{
    public bool StockSaved => StockSavedAt is not null;

    public string SupplierDisplay => string.IsNullOrWhiteSpace(SupplierName) ? "—" : SupplierName;

    public string CompanyDisplay => string.IsNullOrWhiteSpace(CompanyName) ? "—" : CompanyName;
}

/// <summary>
/// One product row for the builder grid — carries a suggested cost/selling
/// price (from the product's display batch, if any) to prefill the invoice
/// line the moment the card is clicked. Twin of
/// <c>ProductRepository::searchForPurchase()</c>.
/// </summary>
public sealed record PurchaseProductOption(
    ulong Id,
    string? Code,
    string Name,
    string? Formula,
    string? Company,
    int Remaining,
    decimal CostPrice,
    decimal SellingPrice)
{
    public string CodeDisplay => string.IsNullOrWhiteSpace(Code) ? "#" + Id : Code!;

    public string CompanyDisplay => string.IsNullOrWhiteSpace(Company) ? "—" : Company;

    public string FormulaDisplay => string.IsNullOrWhiteSpace(Formula) ? "—" : Formula;
}

public sealed record SupplierOption(ulong Id, string Name);

public sealed record CompanyOption(ulong Id, string Name);

/// <summary>
/// One line as posted by the builder. Cost/selling are the suggested prices
/// captured when the product was added to the cart — the create screen never
/// prompts for them; they are adjusted afterwards on the edit screen.
/// </summary>
public sealed record PurchaseLineInput(ulong ProductId, int Quantity, decimal CostPrice, decimal SellingPrice);

/// <summary>The posted body of a new purchase invoice.</summary>
public sealed record PurchaseInvoiceInput
{
    public ulong? SupplierId { get; init; }

    public ulong? CompanyId { get; init; }

    /// <summary>Stable per builder session; a resubmit under the same token is a no-op.</summary>
    public string? IdempotencyKey { get; init; }

    public required IReadOnlyList<PurchaseLineInput> Items { get; init; }
}

/// <summary>One line item's editable fields on the edit screen's line modal.</summary>
public sealed record PurchaseItemUpdateInput(int Quantity, decimal CostPrice, decimal SellingPrice, int? UnitsPerPack);
