using System.Globalization;

namespace Pharmacy.Core.Dashboard;

/// <summary>
/// Port of the web app's <c>App\Services\DashboardService</c>.
/// </summary>
public sealed class DashboardService(IDashboardRepository repo)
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
    /// The expenses series is operating spend only — what we actually pay out,
    /// shown for reference. Profit is gross: revenue minus COGS only, so
    /// operating expenses are not netted out of it. That is deliberate and
    /// matches the Financials report; do not "fix" it here alone.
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

            var revenue = await repo.CashReceivedBetweenAsync(from, to, cancellationToken);
            var expenses = await repo.ExpenseTotalBetweenAsync(from, to, cancellationToken);
            var profit = revenue - await repo.CogsBetweenAsync(from, to, cancellationToken);

            rows.Add(new MonthlyReviewPoint(
                from.ToString("MMM", CultureInfo.InvariantCulture),
                Money.Round(revenue),
                Money.Round(profit),
                Money.Round(expenses)));
        }

        return rows;
    }

    private static DateTime StartOfMonth(DateTime moment)
        => new(moment.Year, moment.Month, 1, 0, 0, 0, moment.Kind);
}
