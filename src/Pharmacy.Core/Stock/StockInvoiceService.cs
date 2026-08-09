namespace Pharmacy.Core.Stock;

/// <summary>
/// The stock-invoices screen. There is no business logic to speak of — the
/// feature is two reads — but the layer stays in place so the view model never
/// touches a repository directly, and so the totals have somewhere to live if
/// the screen ever grows.
/// </summary>
public sealed class StockInvoiceService(IStockInvoiceRepository invoices)
{
    public Task<IReadOnlyList<StockInvoiceRow>> ListAsync(CancellationToken cancellationToken = default) =>
        invoices.ListAsync(cancellationToken);

    public Task<StockInvoiceDetail?> DetailAsync(ulong invoiceId, CancellationToken cancellationToken = default) =>
        invoices.DetailAsync(invoiceId, cancellationToken);
}
