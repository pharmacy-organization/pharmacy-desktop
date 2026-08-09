namespace Pharmacy.Core.Financials;

/// <summary>Completed-sales aggregate for a window. Port of <c>salesAggregate()</c>'s return shape.</summary>
public sealed record SalesAggregate(decimal Revenue, int Count, decimal Subtotal, decimal Discount, decimal Tax);

/// <summary>Outstanding money owed to suppliers, point-in-time.</summary>
public sealed record SupplierDebt(decimal Outstanding, decimal Billed, decimal Paid, int UnpaidRecords, int Suppliers);

/// <summary>Outstanding customer receivables, point-in-time.</summary>
public sealed record CustomerReceivables(decimal Outstanding, int Customers);

/// <summary>Percent-change label + direction vs. the previous comparable window.</summary>
public sealed record FinancialDelta(string Label, bool Up)
{
    public static FinancialDelta Between(decimal current, decimal previous)
    {
        var pct = previous == 0
            ? current > 0 ? 100m : 0m
            : (current - previous) / Math.Abs(previous) * 100m;

        return new FinancialDelta((pct >= 0 ? "+" : string.Empty) + pct.ToString("0.0") + "%", pct >= 0);
    }
}

/// <summary>
/// Today's gross profit (billed revenue − COGS, both untouched by returns)
/// with yesterday as the comparison — always today, regardless of the
/// selected period. <c>Revenue</c> is the Total Sale figure for display only;
/// <c>Value</c> is not computed from it.
/// </summary>
public sealed record DailyProfit(decimal Value, decimal Revenue, FinancialDelta Delta);

public sealed record TopProduct(string Name, int Units, decimal Revenue);

public sealed record SupplierOwed(string Name, decimal Outstanding);

/// <summary>Headline KPI figures for the Financials report.</summary>
public sealed record FinancialKpis(
    decimal Revenue,
    decimal Cogs,
    decimal Expenses,
    decimal Profit,
    decimal Margin,
    int Transactions,
    decimal AvgSale,
    decimal Discount,
    decimal Tax,
    decimal Online,
    decimal Debt,
    decimal Receivables,
    int ReceivableCustomers,
    int Suppliers,
    int SuppliersAdded);

/// <summary>Full report payload for a <see cref="ReportRange"/>.</summary>
public sealed record FinancialReport(
    ReportRange Range,
    FinancialKpis Kpis,
    DailyProfit DailyProfit,
    FinancialDelta RevenueDelta,
    FinancialDelta ProfitDelta,
    SupplierDebt Debt,
    IReadOnlyList<TopProduct> TopProducts,
    IReadOnlyList<SupplierOwed> SuppliersOwed);
