namespace Pharmacy.Core.Purchases;

/// <summary>
/// Purchase invoices — recording stock bought from a supplier, then pushing
/// it into product stock. Port of <c>App\Services\PurchaseService</c>, trimmed
/// to the paths the edit screen actually reaches (see
/// <see cref="IPurchaseRepository"/> for what that leaves out).
/// </summary>
public sealed class PurchaseService(IPurchaseRepository purchases)
{
    public Task<IReadOnlyList<PurchaseInvoiceRow>> ListAsync(CancellationToken cancellationToken = default) =>
        purchases.ListAsync(cancellationToken);

    public Task<PurchaseInvoiceDetail?> DetailAsync(ulong id, CancellationToken cancellationToken = default) =>
        purchases.DetailAsync(id, cancellationToken);

    public Task<IReadOnlyList<SupplierOption>> SuppliersAsync(CancellationToken cancellationToken = default) =>
        purchases.SuppliersAsync(cancellationToken);

    public Task<IReadOnlyList<CompanyOption>> CompaniesAsync(CancellationToken cancellationToken = default) =>
        purchases.CompaniesAsync(cancellationToken);

    /// <summary>Product search for the builder grid, filtered by company / supplier / term.</summary>
    public Task<IReadOnlyList<PurchaseProductOption>> SearchAsync(
        string? term,
        ulong? companyId,
        ulong? supplierId,
        bool zeroStock,
        CancellationToken cancellationToken = default) =>
        purchases.SearchProductsAsync(term, companyId, supplierId, zeroStock, cancellationToken);

    /// <summary>
    /// Records a new purchase invoice. A resubmit under the same idempotency
    /// token (a double-click, a retried request) returns the invoice already
    /// recorded for it rather than creating a second one.
    /// </summary>
    public async Task<PurchaseInvoiceDetail> StoreAsync(
        PurchaseInvoiceInput input,
        ulong userId,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrEmpty(input.IdempotencyKey))
        {
            var existing = await purchases.FindByIdempotencyKeyAsync(input.IdempotencyKey, cancellationToken);

            if (existing is not null)
            {
                return existing;
            }
        }

        return await purchases.CreateAsync(input, userId, cancellationToken);
    }

    /// <summary>Update one line item's qty/prices and return the invoice with recomputed totals.</summary>
    public Task<PurchaseInvoiceDetail?> UpdateItemAsync(
        ulong itemId,
        PurchaseItemUpdateInput input,
        CancellationToken cancellationToken = default) =>
        purchases.UpdateItemAsync(itemId, input, cancellationToken);

    /// <summary>
    /// Remove one line item. Returns the invoice with recomputed totals, or
    /// null if it was the last item — the whole invoice is then gone too.
    /// </summary>
    public Task<PurchaseInvoiceDetail?> DeleteItemAsync(ulong itemId, CancellationToken cancellationToken = default) =>
        purchases.DeleteItemAsync(itemId, cancellationToken);

    /// <summary>
    /// Pushes an invoice's items into product stock. A no-op (returns the
    /// invoice unchanged) once already saved, or when it has no items left.
    /// </summary>
    public async Task<PurchaseInvoiceDetail?> SaveToStockAsync(ulong id, CancellationToken cancellationToken = default)
    {
        var invoice = await purchases.DetailAsync(id, cancellationToken);

        if (invoice is null || invoice.StockSaved || invoice.Items.Count == 0)
        {
            return invoice;
        }

        return await purchases.SaveToStockAsync(id, cancellationToken);
    }
}
