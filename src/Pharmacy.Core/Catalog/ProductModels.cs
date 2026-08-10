namespace Pharmacy.Core.Catalog;

/// <summary>
/// One row of the products listing — the columns
/// <c>ProductController::index()</c> maps for DataTables, with its
/// <c>withCount</c>/<c>withSum</c> aggregates over the product's stock batches.
/// </summary>
public sealed record ProductRow(
    ulong Id,
    string Name,
    string? Code,
    string? Image,
    ulong? FormulaId,
    string? FormulaName,
    ulong? CompanyId,
    string? CompanyName,
    bool AllowsLooseSale,
    uint? LowStockThreshold,
    int BatchCount,
    int Quantity,
    int Remaining,
    decimal Amount,
    decimal CostAmount)
{
    /// <summary>Twin of <c>Product::DEFAULT_LOW_STOCK_THRESHOLD</c>.</summary>
    public const int DefaultLowStockThreshold = 5;

    /// <summary>Twin of <c>Product::lowStockThreshold()</c>.</summary>
    public int EffectiveLowStockThreshold => (int?)LowStockThreshold ?? DefaultLowStockThreshold;

    /// <summary>Twin of <c>Product::isLowStock()</c> — packs remaining below the reorder level.</summary>
    public bool IsLowStock => Remaining < EffectiveLowStockThreshold;

    /// <summary>The em dash the listing shows for an unset code / company.</summary>
    public string CodeDisplay => string.IsNullOrWhiteSpace(Code) ? "—" : Code;

    public string CompanyDisplay => string.IsNullOrWhiteSpace(CompanyName) ? "—" : CompanyName;

    /// <summary>The web listing prints "n/a" rather than a dash for a missing formula.</summary>
    public string FormulaDisplay => string.IsNullOrWhiteSpace(FormulaName) ? "n/a" : FormulaName;

    public bool HasImage => !string.IsNullOrWhiteSpace(Image);

    /// <summary>
    /// Only a remote URL can be opened here — a path on the web app's local
    /// public disk (the other kind <c>Product::imageUrl()</c> resolves) is not
    /// reachable from this client. Twin of <see cref="Pharmacy.Core.Suppliers.SupplierSupplyRow.ReceiptUrl"/>.
    /// </summary>
    public string? ImageUrl =>
        HasImage && (Image!.StartsWith("http://") || Image.StartsWith("https://"))
            ? Image
            : null;
}

/// <summary>
/// One stock batch as the edit screen shows it. The derived flags are ports of
/// the <c>@php</c> block at the top of each <c>.qty-row</c> in
/// <c>products/edit.blade.php</c>.
/// </summary>
public sealed record BatchRow(
    ulong Id,
    int Quantity,
    int Remaining,
    int UnitsPerPack,
    int LooseRemaining,
    decimal CostPrice,
    decimal RetailPrice,
    decimal UnitSellingPrice,
    decimal Amount,
    decimal CostAmount,
    DateOnly? ExpiryDate,
    DateTime? CreatedAt)
{
    /// <summary>Twin of <c>Quantity::unitsPerPack()</c> — never below 1.</summary>
    public int PackSize => Math.Max(1, UnitsPerPack);

    /// <summary>Twin of <c>Quantity::unitsRemaining()</c> — loose pool plus unopened packs.</summary>
    public int UnitsRemaining => LooseRemaining + (Remaining * PackSize);

    /// <summary>
    /// Something has been sold from this batch. Compared in pieces, not packs,
    /// so a loose sale that drew from an already-open pack counts even though
    /// it left <c>remaining</c> untouched.
    /// </summary>
    public bool IsSold => Quantity * PackSize > UnitsRemaining;

    /// <summary>
    /// Oversold "debt" batch: units went negative because a sale was rung
    /// before its purchase invoice was keyed in. Shown, not hidden — the
    /// negative reconciles when the missing stock is added.
    /// </summary>
    public bool IsDebt => UnitsRemaining < 0;

    public bool IsSoldOut => UnitsRemaining == 0;
}

/// <summary>A product with its batches — what the edit screen loads.</summary>
public sealed record ProductDetail(ProductRow Product, IReadOnlyList<BatchRow> Batches);

/// <summary>The editable product fields.</summary>
public sealed record ProductInput
{
    public required string Name { get; init; }

    /// <summary>Barcode; optional but <b>unique</b> across products when set.</summary>
    public string? Code { get; init; }

    /// <summary>
    /// A remote http(s) URL, or null to clear it. The web form also accepts an
    /// uploaded file written to its own local disk — this client has no path
    /// to that disk, so only the URL form is editable here (see
    /// <see cref="ProductRow.ImageUrl"/>). Whatever is typed replaces the
    /// stored value outright; there is no "leave untouched" state.
    /// </summary>
    public string? Image { get; init; }

    public ulong? FormulaId { get; init; }

    public ulong? CompanyId { get; init; }

    /// <summary>Blank falls back to <see cref="ProductRow.DefaultLowStockThreshold"/>.</summary>
    public uint? LowStockThreshold { get; init; }

    public bool AllowsLooseSale { get; init; }

    /// <summary>At least one batch, matching the form's <c>required|array|min:1</c>.</summary>
    public required IReadOnlyList<BatchInput> Batches { get; init; }
}

/// <summary>
/// One batch as posted by the edit form. Only the fields the user actually
/// types are here — <c>remaining</c>, <c>unit_selling_price</c>, <c>amount</c>
/// and <c>cost_amount</c> are all derived server-side, so accepting them from
/// the caller would just invite them to disagree.
/// </summary>
public sealed record BatchInput
{
    /// <summary>Null for a batch being added; the row's id when editing one.</summary>
    public ulong? Id { get; init; }

    public int Quantity { get; init; }

    public int UnitsPerPack { get; init; } = 1;

    /// <summary>
    /// Loose tablets in already-opened packs. Null leaves the stored value
    /// alone — the form does not post it for a debt batch, whose negative pool
    /// must survive.
    /// </summary>
    public int? LooseRemaining { get; init; }

    public decimal CostPrice { get; init; }

    /// <summary>Selling price per pack. The per-unit price is derived from it.</summary>
    public decimal RetailPrice { get; init; }

    public DateOnly? ExpiryDate { get; init; }
}

/// <summary>The listing's two server-side filters, from the toolbar above the table.</summary>
/// <param name="CompanyId">Null shows every company.</param>
/// <param name="LowStockOnly">The "Low stock" chip toggle.</param>
public sealed record ProductFilter(ulong? CompanyId = null, bool LowStockOnly = false);
