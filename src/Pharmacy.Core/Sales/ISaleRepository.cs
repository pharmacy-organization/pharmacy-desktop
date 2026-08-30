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

    /// <summary>Live product search for the till grid, stocked and priced.</summary>
    Task<IReadOnlyList<PosProductOption>> SearchProductsAsync(
        string? term,
        ulong? companyId,
        CancellationToken cancellationToken = default);

    /// <summary>Held sales for the till's recall bar, newest first.</summary>
    Task<IReadOnlyList<HeldSaleSummary>> HeldSalesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Re-prices a held sale's lines from the current catalogue for the cart.
    /// The held record itself is left alone — it is only consumed once the
    /// resumed cart is actually recorded (see <see cref="RecordSaleAsync"/>'s
    /// <c>resume_id</c>).
    /// </summary>
    Task<ResumeResult> ResumeHeldAsync(ulong saleId, CancellationToken cancellationToken = default);

    /// <summary>Discards a held sale. False if it is not held, or already gone.</summary>
    Task<bool> DiscardHeldAsync(ulong saleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// A regular customer's most recent completed order, re-priced from
    /// today's catalogue for the repeat-order picker. Products no longer
    /// available, no longer sold loose, or with no price set are dropped and
    /// reported back. Never mutates the original sale.
    /// </summary>
    Task<RepeatOrderResult> RepeatOrderAsync(ulong customerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Completed orders eligible for in-place editing — a completed sale with
    /// nothing returned, credit sales included — newest first, optionally
    /// narrowed to one day.
    /// </summary>
    Task<IReadOnlyList<EditableOrderSummary>> EditableOrdersAsync(
        DateOnly? date = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads a completed sale into the till's edit cart, re-priced from
    /// today's catalogue (per-batch segments of one product+mode collapsed
    /// back to a single cart line). <see cref="OrderEditResult.NotFound"/>-shaped
    /// when the sale is gone or no longer editable (held/returned).
    /// </summary>
    Task<OrderEditResult> OrderForEditAsync(ulong saleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves an in-place edit over an existing completed sale: hands back the
    /// originally-sold stock, then re-prices and re-deducts the edited cart
    /// (FIFO, row-locked) so only the net stock delta moves. Fails with a
    /// <c>"sale"</c> field error if the order is no longer editable.
    /// </summary>
    Task<CheckoutOutcome> UpdateSaleAsync(
        ulong saleId,
        SaleEditInput input,
        ulong cashierId,
        CancellationToken cancellationToken = default);

    /// <summary>The order already recorded for this idempotency token, or null.</summary>
    Task<OrderDetail?> FindByIdempotencyKeyAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>The most recently completed sale (id + reference only) — feeds the till's "Return last sale" shortcut.</summary>
    Task<LastSaleResult> LatestCompletedSaleAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Corrects a completed, non-credit sale's payment channel (cash/online
    /// split) after the fact. Null when the sale is gone, held, or credit.
    /// </summary>
    Task<OrderDetail?> UpdatePaymentMethodAsync(
        ulong saleId,
        bool isOnline,
        decimal onlineAmount,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a checkout. Prices are resolved server-side from the live
    /// catalogue, never from the caller. A completed sale deducts stock
    /// FIFO under a row lock (see the concrete repository); a held sale only
    /// quotes prices. A resubmit under the same idempotency token returns the
    /// sale already recorded for it.
    /// </summary>
    Task<CheckoutOutcome> RecordSaleAsync(
        CheckoutInput input,
        ulong cashierId,
        CancellationToken cancellationToken = default);
}
