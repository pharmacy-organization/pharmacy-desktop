namespace Pharmacy.Core.Financials;

/// <summary>Port of <c>App\Services\FinancialService</c>.</summary>
public sealed class FinancialService(IFinancialRepository repo)
{
    /// <summary>Full financial report for a range: headline KPIs, top products and supplier-debt breakdown.</summary>
    public async Task<FinancialReport> ReportAsync(ReportRange range, CancellationToken cancellationToken = default)
    {
        var (from, to) = (range.From, range.To);
        var (prevFrom, prevTo) = range.Previous();

        var sales = await repo.SalesAggregateAsync(from, to, cancellationToken);
        var cogs = await repo.CogsBetweenAsync(from, to, cancellationToken);
        var opex = await repo.ExpensesBetweenAsync(from, to, cancellationToken);

        // Profit is gross: billed revenue − COGS. Built from billedRevenueBetween(),
        // NOT sales.Revenue (which nets returns) — a later return must never move
        // gross/daily profit, only the Total Sale figure it's reported alongside.
        var billed = await repo.BilledRevenueBetweenAsync(from, to, cancellationToken);
        var profit = billed - cogs;

        var prevRevenue = await repo.SalesRevenueBetweenAsync(prevFrom, prevTo, cancellationToken);
        var prevProfit = await repo.BilledRevenueBetweenAsync(prevFrom, prevTo, cancellationToken)
            - await repo.CogsBetweenAsync(prevFrom, prevTo, cancellationToken);

        var debt = await repo.SupplierDebtAsync(cancellationToken);
        var receivables = await repo.CustomerReceivablesAsync(cancellationToken);

        var monthStart = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);

        var kpis = new FinancialKpis(
            Revenue: sales.Revenue,
            Cogs: cogs,
            Expenses: opex,
            Profit: profit,
            Margin: sales.Revenue > 0 ? profit / sales.Revenue * 100m : 0m,
            Transactions: sales.Count,
            AvgSale: sales.Count > 0 ? sales.Revenue / sales.Count : 0m,
            Discount: sales.Discount,
            Tax: sales.Tax,
            Online: await repo.OnlineReceivedBetweenAsync(from, to, cancellationToken),
            Debt: debt.Outstanding,
            Receivables: receivables.Outstanding,
            ReceivableCustomers: receivables.Customers,
            Suppliers: await repo.ActiveSuppliersAsync(cancellationToken),
            SuppliersAdded: await repo.SuppliersAddedBetweenAsync(monthStart, monthStart.AddMonths(1), cancellationToken));

        return new FinancialReport(
            Range: range,
            Kpis: kpis,
            DailyProfit: await DailyProfitAsync(cancellationToken),
            RevenueDelta: FinancialDelta.Between(sales.Revenue, prevRevenue),
            ProfitDelta: FinancialDelta.Between(profit, prevProfit),
            Debt: debt,
            TopProducts: await repo.TopProductsAsync(from, to, cancellationToken: cancellationToken),
            SuppliersOwed: await repo.SuppliersOwedAsync(cancellationToken: cancellationToken));
    }

    /// <summary>
    /// Today's gross profit with yesterday as the comparison. Always today —
    /// this card ignores the period selector on purpose.
    /// </summary>
    private async Task<DailyProfit> DailyProfitAsync(CancellationToken cancellationToken)
    {
        var today = DateTime.Now.Date;
        var tomorrow = today.AddDays(1);
        var yesterday = today.AddDays(-1);

        var profit = await repo.BilledRevenueBetweenAsync(today, tomorrow, cancellationToken)
            - await repo.CogsBetweenAsync(today, tomorrow, cancellationToken);
        var prev = await repo.BilledRevenueBetweenAsync(yesterday, today, cancellationToken)
            - await repo.CogsBetweenAsync(yesterday, today, cancellationToken);

        return new DailyProfit(
            profit,
            await repo.SalesRevenueBetweenAsync(today, tomorrow, cancellationToken),
            FinancialDelta.Between(profit, prev));
    }
}
