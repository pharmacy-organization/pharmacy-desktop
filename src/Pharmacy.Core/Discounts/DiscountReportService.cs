using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Discounts;

/// <summary>Port of <c>App\Services\DiscountReportService</c>.</summary>
public sealed class DiscountReportService(IDiscountReportRepository repo)
{
    /// <summary>
    /// Discount report for a period: headline totals, the fixed/percent
    /// split, per-day and per-month breakdowns, and the discounted orders
    /// themselves.
    /// </summary>
    public async Task<DiscountReport> ReportAsync(FinancialPeriod period, CancellationToken cancellationToken = default)
    {
        var (from, to) = period.Range();

        var summary = await repo.SummaryAsync(from, to, cancellationToken);
        var daily = await repo.DailyAsync(from, to, cancellationToken);
        var monthly = await repo.MonthlyAsync(from, to, cancellationToken);
        var orders = await repo.OrdersAsync(from, to, cancellationToken: cancellationToken);

        var kpis = new DiscountKpis(
            Discount: summary.Discount,
            Orders: summary.Orders,
            Avg: summary.Orders > 0 ? summary.Discount / summary.Orders : 0m,
            Rate: summary.Subtotal > 0 ? summary.Discount / summary.Subtotal * 100m : 0m,
            Fixed: summary.Fixed,
            Percent: summary.Percent,
            Line: summary.Line);

        return new DiscountReport(period, kpis, daily, monthly, orders);
    }
}
