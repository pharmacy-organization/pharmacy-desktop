using System.Globalization;
using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Inventory;

/// <summary>
/// Port of the web app's <c>App\Services\InventoryService</c>.
/// </summary>
public sealed class InventoryService(IInventoryRepository repo)
{
    /// <summary>Packs remaining at or below this (but above zero) flags a product as low stock.</summary>
    private const int LowStockThreshold = 10;

    /// <summary>Months of history in the movement table and chart.</summary>
    private const int MovementMonths = 12;

    /// <summary>
    /// Per-month stock movement for the last twelve months, oldest first, all
    /// in pieces: <c>opening + received − sold + returned = closing</c>.
    ///
    /// Closing is anchored to actual current stock and unwound backwards
    /// through each month's movements, so the latest month's closing equals the
    /// live figure exactly. Earlier months are reconstructed and drift only if
    /// batches were edited or deleted mid-window — no stock ledger is kept.
    /// </summary>
    public async Task<IReadOnlyList<MovementMonth>> MonthlyMovementAsync(
        CancellationToken cancellationToken = default)
    {
        var start = StartOfMonth(DateTime.Now);

        var months = new List<(string Month, int Received, decimal InValue, int Sold, decimal SoldValue, int Returned)>(MovementMonths);

        for (var i = MovementMonths - 1; i >= 0; i--)
        {
            var from = start.AddMonths(-i);
            var to = from.AddMonths(1);

            var received = await repo.ReceivedPiecesAsync(from, to, cancellationToken);
            var sold = await repo.SoldPiecesAsync(from, to, cancellationToken);
            var returned = await repo.ReturnedPiecesAsync(from, to, cancellationToken);

            months.Add((
                from.ToString("MMM yyyy", CultureInfo.InvariantCulture),
                received.Pieces,
                received.Value,
                sold.Pieces,
                sold.Revenue,
                returned));
        }

        // Anchor the most recent closing to live stock, then unwind backwards:
        // opening = closing − received + sold − returned.
        var rows = new MovementMonth[months.Count];
        var closing = await repo.CurrentPiecesAsync(cancellationToken);

        for (var k = months.Count - 1; k >= 0; k--)
        {
            var m = months[k];
            var opening = closing - m.Received + m.Sold - m.Returned;

            rows[k] = new MovementMonth(
                m.Month,
                Math.Max(0, opening),
                m.Received,
                m.InValue,
                m.Sold,
                m.SoldValue,
                m.Returned,
                Math.Max(0, closing));

            closing = opening;
        }

        return rows;
    }

    /// <summary>
    /// Current period against the previous one, received and sold in pieces
    /// with percent deltas. All-time falls back to this month vs last month.
    /// </summary>
    public async Task<PeriodComparison> PeriodComparisonAsync(
        InventoryPeriod period,
        CancellationToken cancellationToken = default)
    {
        var current = period.CurrentWindow() ?? MonthWindow(0);
        var previous = period.PreviousWindow() ?? MonthWindow(-1);

        var currentIn = await repo.ReceivedPiecesAsync(current.From, current.To, cancellationToken);
        var previousIn = await repo.ReceivedPiecesAsync(previous.From, previous.To, cancellationToken);
        var currentSold = await repo.SoldPiecesAsync(current.From, current.To, cancellationToken);
        var previousSold = await repo.SoldPiecesAsync(previous.From, previous.To, cancellationToken);

        return new PeriodComparison(
            new ComparisonCard(
                currentIn.Pieces,
                currentIn.Value,
                previousIn.Pieces,
                Delta.Between(currentIn.Pieces, previousIn.Pieces)),
            new ComparisonCard(
                currentSold.Pieces,
                currentSold.Revenue,
                previousSold.Pieces,
                Delta.Between(currentSold.Pieces, previousSold.Pieces)));
    }

    /// <summary>
    /// Headline figures across all products. Remaining, stock value and the
    /// level counts are always live; stock-in and sold are scoped to the period
    /// (pieces received/sold in the window) when one is selected.
    /// </summary>
    public async Task<InventorySummary> SummaryAsync(
        InventoryPeriod period,
        CancellationToken cancellationToken = default)
    {
        var totals = await repo.TotalsAsync(cancellationToken);
        var levels = await repo.StockLevelsAsync(LowStockThreshold, cancellationToken);
        var window = period.CurrentWindow();

        int packsIn;
        int sold;

        if (window is null)
        {
            packsIn = totals.PacksIn;
            sold = totals.Sold;
        }
        else
        {
            packsIn = (await repo.ReceivedPiecesAsync(window.Value.From, window.Value.To, cancellationToken)).Pieces;
            sold = (await repo.SoldPiecesAsync(window.Value.From, window.Value.To, cancellationToken)).Pieces;
        }

        return new InventorySummary(
            await repo.ProductCountAsync(cancellationToken),
            packsIn,
            totals.Remaining,
            sold,
            totals.StockValue,
            totals.RetailValue,
            levels.Low,
            levels.Out,
            LowStockThreshold,
            Periodable: window is not null);
    }

    /// <summary>The per-product rollup, scoped to the period.</summary>
    public Task<IReadOnlyList<InventoryRow>> RollupAsync(
        InventoryPeriod period,
        CancellationToken cancellationToken = default)
    {
        var window = period.CurrentWindow();

        return repo.RollupAsync(window?.From, window?.To, cancellationToken);
    }

    /// <summary><c>[from, to)</c> for the current month, offset by <paramref name="months"/>.</summary>
    private static (DateTime From, DateTime To) MonthWindow(int months)
    {
        var from = StartOfMonth(DateTime.Now).AddMonths(months);

        return (from, from.AddMonths(1));
    }

    private static DateTime StartOfMonth(DateTime moment)
        => new(moment.Year, moment.Month, 1, 0, 0, 0, moment.Kind);
}
