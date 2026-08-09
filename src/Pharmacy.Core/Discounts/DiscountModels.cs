using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Discounts;

/// <summary>Raw headline totals for a window, straight off the query. Port of <c>summary()</c>'s return shape.</summary>
public sealed record DiscountSummary(
    decimal Discount,
    int Orders,
    decimal Subtotal,
    decimal Fixed,
    decimal Percent,
    decimal Line);

/// <summary>Display-ready KPI figures, <c>Avg</c>/<c>Rate</c> derived by the service.</summary>
public sealed record DiscountKpis(
    decimal Discount,
    int Orders,
    decimal Avg,
    decimal Rate,
    decimal Fixed,
    decimal Percent,
    decimal Line);

/// <summary>Per-day discount total.</summary>
public sealed record DailyDiscountRow(DateOnly Date, int Orders, decimal Discount);

/// <summary>Per-month discount total.</summary>
public sealed record MonthlyDiscountRow(int Year, int Month, int Orders, decimal Discount);

/// <summary>One discounted order, combined sale-level + per-line discount already summed.</summary>
public sealed record DiscountOrderRow(
    ulong Id,
    string Reference,
    DateTime CreatedAt,
    string? CashierName,
    string DiscountType,
    decimal DiscountValue,
    decimal LineDiscount,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal Total)
{
    public decimal TotalDiscount => DiscountAmount + LineDiscount;
}

/// <summary>Full report payload for a period.</summary>
public sealed record DiscountReport(
    FinancialPeriod Period,
    DiscountKpis Kpis,
    IReadOnlyList<DailyDiscountRow> Daily,
    IReadOnlyList<MonthlyDiscountRow> Monthly,
    IReadOnlyList<DiscountOrderRow> Orders);
