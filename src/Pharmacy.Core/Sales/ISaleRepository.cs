namespace Pharmacy.Core.Sales;

/// <summary>
/// Data access for the orders screen — the reads behind
/// <c>SaleController</c> plus the one write behind <c>SaleReturnController</c>.
/// </summary>
public interface ISaleRepository
{
    /// <summary>Orders matching the filter, newest first. Held sales are never included.</summary>
    Task<IReadOnlyList<OrderRow>> ListAsync(
        OrderFilter filter,
        CancellationToken cancellationToken = default);

    /// <summary>A single order with its lines and return history, or null if it is gone.</summary>
    Task<OrderDetail?> DetailAsync(ulong saleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Books a return against an order: restock, record the refund, mark the
    /// lines, and flip the order to <c>returned</c> once every line has come
    /// back.
    ///
    /// The whole operation lives here rather than being orchestrated from the
    /// service, and deliberately so. The refund is computed from the
    /// <em>stored</em> line prices and the <em>stored</em> returned quantities,
    /// which have to be read inside the same transaction as the write — a
    /// return processed on another till between a read and a write would
    /// otherwise be handed back twice. The web app has the same reads and
    /// writes inside one <c>DB::transaction</c>; the only difference is which
    /// layer holds it.
    ///
    /// Lines that fail validation abort the whole return, exactly as the
    /// ValidationException does on the web — nothing is restocked in part.
    /// </summary>
    /// <param name="userId">Who processed it; stamped on the return record.</param>
    Task<ReturnOutcome> ProcessReturnAsync(
        ulong saleId,
        IReadOnlyList<ReturnLineInput> lines,
        ulong userId,
        string? reason,
        CancellationToken cancellationToken = default);
}
