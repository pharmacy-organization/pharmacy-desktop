namespace Pharmacy.Core.Sales;

/// <summary>
/// The orders screen and its returns. Port of <c>SaleController</c> plus the
/// parts of <c>SaleReturnService</c> that do not need the transaction — the
/// rest is documented on <see cref="ISaleRepository.ProcessReturnAsync"/>.
/// </summary>
public sealed class SaleService(ISaleRepository sales)
{
    /// <summary><c>reason</c> is <c>nullable|string|max:255</c> on the web form request.</summary>
    private const int ReasonMaxLength = 255;

    public Task<IReadOnlyList<OrderRow>> ListAsync(
        OrderFilter filter,
        CancellationToken cancellationToken = default) =>
        sales.ListAsync(filter, cancellationToken);

    public Task<OrderDetail?> DetailAsync(ulong saleId, CancellationToken cancellationToken = default) =>
        sales.DetailAsync(saleId, cancellationToken);

    /// <summary>
    /// Books a return. The two checks here are the ones
    /// <c>StoreSaleReturnRequest</c> makes before the controller is ever
    /// reached; everything that depends on the stored order is checked inside
    /// the transaction.
    /// </summary>
    public async Task<ReturnOutcome> ProcessReturnAsync(
        ulong saleId,
        IReadOnlyList<ReturnLineInput> lines,
        ulong userId,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var wanted = lines.Where(l => l.Quantity > 0).ToList();

        if (wanted.Count == 0)
        {
            return ReturnOutcome.Failed("items", "Select at least one item to return.");
        }

        if (reason is { Length: > ReasonMaxLength })
        {
            return ReturnOutcome.Failed(
                "reason",
                $"The reason may not be greater than {ReasonMaxLength} characters.");
        }

        return await sales.ProcessReturnAsync(saleId, wanted, userId, reason, cancellationToken);
    }
}
