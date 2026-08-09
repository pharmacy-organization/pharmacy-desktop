namespace Pharmacy.Core.Inventory;

/// <summary>
/// Data access behind the inventory report. Declared here so
/// <c>Pharmacy.Core</c> stays free of EF Core.
///
/// Every window is <c>[from, to)</c> as the docblocks say — but note the web
/// repository actually writes <c>whereBetween</c>, which is inclusive at both
/// ends. That is preserved rather than tidied, so the two clients agree; fix
/// it in the web app first if it should change.
/// </summary>
public interface IInventoryRepository
{
    /// <summary>
    /// Stock received in the window: batches created in it, counted in pieces
    /// (packs × units_per_pack) so it shares one unit with the sold and
    /// returned figures, plus the batch cost value.
    /// </summary>
    Task<ReceivedTotals> ReceivedPiecesAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stock sold gross (before returns) in the window from transacted sales,
    /// in pieces. Pack lines convert via the product's units_per_pack; loose
    /// lines are already pieces.
    /// </summary>
    Task<SoldTotals> SoldPiecesAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stock handed back in the window via returns, in pieces — dated by the
    /// return event, not the original sale.
    /// </summary>
    Task<int> ReturnedPiecesAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>Live stock in pieces: remaining packs × units_per_pack + the loose pool.</summary>
    Task<int> CurrentPiecesAsync(CancellationToken cancellationToken = default);

    Task<StockTotals> TotalsAsync(CancellationToken cancellationToken = default);

    Task<int> ProductCountAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// How many products have no packs left, and how many have between 1 and
    /// <paramref name="lowThreshold"/>.
    /// </summary>
    Task<StockLevels> StockLevelsAsync(int lowThreshold, CancellationToken cancellationToken = default);

    /// <summary>
    /// The per-product rollup. Pass null bounds for the all-time view, which
    /// counts packs off the batch table; pass a window to scope received/sold
    /// to pieces moved in it while remaining and value stay live.
    /// </summary>
    Task<IReadOnlyList<InventoryRow>> RollupAsync(
        DateTime? from,
        DateTime? to,
        CancellationToken cancellationToken = default);
}
