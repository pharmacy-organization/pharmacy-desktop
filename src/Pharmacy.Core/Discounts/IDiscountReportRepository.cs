namespace Pharmacy.Core.Discounts;

public interface IDiscountReportRepository
{
    /// <summary>Headline discount figures for completed sales in [from, to).</summary>
    Task<DiscountSummary> SummaryAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>Per-day discount totals in [from, to), oldest first.</summary>
    Task<IReadOnlyList<DailyDiscountRow>> DailyAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>Per-month discount totals in [from, to), oldest first.</summary>
    Task<IReadOnlyList<MonthlyDiscountRow>> MonthlyAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>The discounted orders themselves in [from, to), newest first, capped for readability.</summary>
    Task<IReadOnlyList<DiscountOrderRow>> OrdersAsync(DateTime from, DateTime to, int limit = 100, CancellationToken cancellationToken = default);
}
