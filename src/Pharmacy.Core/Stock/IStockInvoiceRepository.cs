namespace Pharmacy.Core.Stock;

/// <summary>
/// Data access for stock invoices. Read-only, and that is not an omission:
/// <c>StockInvoiceController</c> registers only <c>index</c> and <c>show</c>.
/// Invoices are written by the Add-quantities builder
/// (<c>StockQuantityController::store()</c>), which is its own screen.
/// </summary>
public interface IStockInvoiceRepository
{
    /// <summary>Every invoice with the number of batches under it, newest first.</summary>
    Task<IReadOnlyList<StockInvoiceRow>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The invoice's batches with their product names, in id order — the order
    /// they were saved in, which is what the web view loads.
    /// Returns null when no such invoice exists.
    /// </summary>
    Task<StockInvoiceDetail?> DetailAsync(ulong invoiceId, CancellationToken cancellationToken = default);
}
