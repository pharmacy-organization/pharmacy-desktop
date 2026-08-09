namespace Pharmacy.Core.Purchases;

/// <summary>
/// Data access for purchase invoices. Declared here so <c>Pharmacy.Core</c>
/// stays free of EF Core; the implementation lives in <c>Pharmacy.Data</c>.
///
/// The whole-invoice replace (<c>PurchaseController::update</c> /
/// <c>PurchaseService::update</c> on the web side) is not ported — the web
/// edit screen never actually calls it; once created, an invoice is only
/// ever touched through the per-item update/delete below.
/// </summary>
public interface IPurchaseRepository
{
    /// <summary>Every invoice, newest first, with its item count and supplier name.</summary>
    Task<IReadOnlyList<PurchaseInvoiceRow>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>A single invoice with its items, or null if it no longer exists.</summary>
    Task<PurchaseInvoiceDetail?> DetailAsync(ulong id, CancellationToken cancellationToken = default);

    /// <summary>Resolve an already-recorded invoice by its per-submit token, if any.</summary>
    Task<PurchaseInvoiceDetail?> FindByIdempotencyKeyAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a new invoice: assigns the next reference, snapshots product
    /// names from the catalogue, and computes line/subtotal totals.
    /// </summary>
    Task<PurchaseInvoiceDetail> CreateAsync(PurchaseInvoiceInput input, ulong userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates one line item's qty/prices/pack size and recomputes the header
    /// totals. Returns the refreshed invoice.
    /// </summary>
    Task<PurchaseInvoiceDetail?> UpdateItemAsync(ulong itemId, PurchaseItemUpdateInput input, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes one line item and recomputes the header totals. If it was the
    /// last line, the whole invoice is deleted and null is returned.
    /// </summary>
    Task<PurchaseInvoiceDetail?> DeleteItemAsync(ulong itemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pushes the invoice's items into product stock as new <c>Quantity</c>
    /// batches, grouped under a new stock invoice named after the purchase
    /// reference. Assumed not already saved and not empty — the caller
    /// (<see cref="PurchaseService"/>) checks both before calling this.
    /// </summary>
    Task<PurchaseInvoiceDetail> SaveToStockAsync(ulong id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Products for the builder grid: optional text search + company filter +
    /// supplier filter (restricted to the companies that supplier supplies).
    /// No filter → a default 50 rows; any filter → every match.
    /// </summary>
    Task<IReadOnlyList<PurchaseProductOption>> SearchProductsAsync(
        string? term,
        ulong? companyId,
        ulong? supplierId,
        bool zeroStock,
        CancellationToken cancellationToken = default);

    /// <summary>Every supplier, name order — the builder's supplier picker.</summary>
    Task<IReadOnlyList<SupplierOption>> SuppliersAsync(CancellationToken cancellationToken = default);

    /// <summary>Every company, name order — the builder's company picker.</summary>
    Task<IReadOnlyList<CompanyOption>> CompaniesAsync(CancellationToken cancellationToken = default);
}
