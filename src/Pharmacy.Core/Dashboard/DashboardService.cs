using System.Globalization;
using Pharmacy.Core.Financials;

namespace Pharmacy.Core.Dashboard;

/// <summary>
/// Port of the web app's <c>App\Services\DashboardService</c>.
/// </summary>
public sealed class DashboardService(IDashboardRepository repo, IFinancialRepository financials)
{
    /// <summary>How many months the monthly-review series covers, current month included.</summary>
    private const int ReviewMonths = 6;

    /// <summary>
    /// Live metrics payload: the monthly review series and the
    /// inventory-by-category breakdown.
    /// </summary>
    public async Task<DashboardMetrics> MetricsAsync(CancellationToken cancellationToken = default)
    {
        var chart = await MonthlyReviewAsync(cancellationToken);
        var inventory = await repo.InventoryByCategoryAsync(cancellationToken);

        return new DashboardMetrics(chart, inventory);
    }

    /// <summary>
    /// Monthly review series for the last six months.
    ///
    /// <c>Revenue</c> is Total Sale (net of returns, <c>salesRevenueBetween</c>).
    /// <c>Profit</c> is gross — billed revenue minus COGS, deliberately NOT
    /// derived from <c>Revenue</c> — so a return never moves the profit line,
    /// only the revenue line it's plotted alongside. The expenses series is
    /// operating spend only, shown for reference and not netted into profit.
    /// That is deliberate and matches the Financials report; do not "fix" it
    /// here alone.
    /// </summary>
    private async Task<IReadOnlyList<MonthlyReviewPoint>> MonthlyReviewAsync(
        CancellationToken cancellationToken)
    {
        var start = StartOfMonth(DateTime.Now);
        var rows = new List<MonthlyReviewPoint>(ReviewMonths);

        for (var i = ReviewMonths - 1; i >= 0; i--)
        {
            var from = start.AddMonths(-i);
            var to = from.AddMonths(1);

            var revenue = await financials.SalesRevenueBetweenAsync(from, to, cancellationToken);
            var expenses = await financials.ExpensesBetweenAsync(from, to, cancellationToken);
            var billed = await financials.BilledRevenueBetweenAsync(from, to, cancellationToken);
            var cogs = await financials.CogsBetweenAsync(from, to, cancellationToken);

            rows.Add(new MonthlyReviewPoint(
                from.ToString("MMM", CultureInfo.InvariantCulture),
                Money.Round(revenue),
                Money.Round(billed - cogs),
                Money.Round(expenses)));
        }

        return rows;
    }

    private static DateTime StartOfMonth(DateTime moment)
        => new(moment.Year, moment.Month, 1, 0, 0, 0, moment.Kind);
}
